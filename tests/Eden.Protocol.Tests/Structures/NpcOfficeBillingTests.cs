using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Protocol.Tests.Alliances;
using Eden.Protocol.Tests.Persistence;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class NpcOfficeBillingTests
{
    private const int StationId = HomeStationTestData.Origin;
    private const int MasterDivision = CorporationWalletRules.MasterKey;
    private const int BillingDivision = MasterDivision + 1;

    [Fact]
    public void NpcOfficeBillsFreezeIssuedPricesAndSettleManualAndAutomaticTerms()
    {
        using Fixture fixture = new(liveWorld: true);
        var services = fixture.Db.Services;
        var storage = services.GetRequiredService<ICorporationStorage>();
        var billing = services.GetRequiredService<ICorporationBilling>();
        var wallet = services.GetRequiredService<ICorporationWallet>();
        var database = new WorldDatabase(fixture.Db.Path);
        using (CatalogDbContext catalog = new(database.CatalogPath, writable: true))
        {
            const string rentalBill = "{\"billTypeName\":\"Rental Bill\"}";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SourceRecord VALUES ('client/billtypes','2',{rentalBill})");
        }
        int npcOwner = database.Catalog.FindStation(StationId)!.OwnerId;
        var office = Rent(fixture);
        var invoice = Assert.Single(billing.OfficeInvoices(fixture.PilotId));
        Assert.Equal((office.Id, npcOwner, office.FeeCents), (invoice.OfficeId, invoice.CreditorId, invoice.AmountCents));

        long nextPrice = office.FeeCents + 123;
        using (var action = services.GetRequiredService<LiveWorld>().Economy.Begin(TransactionParticipants.None))
        {
            action.Set<SavedCorporationOfficeSettings>().Find(1)!.RentalFeeCents = nextPrice;
            action.Commit();
        }
        AllianceBillingTests.Fund(fixture.Db, fixture.CorporationId, office.FeeCents + nextPrice + 1, BillingDivision);
        Assert.True(billing.PayOfficeInvoice(fixture.PilotId, invoice.Id, BillingDivision));
        Assert.True(billing.PayOfficeInvoice(fixture.PilotId, invoice.Id, BillingDivision));
        Assert.Equal(nextPrice + 1, wallet.Balance(fixture.PilotId, BillingDivision));

        billing.Save(fixture.PilotId, new(fixture.CorporationId, BillingDivision, [new(CorporationOfficeBillingRules.BillType, true)]));
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(invoice.DueAt);
        var renewal = Assert.Single(billing.OfficeInvoices(fixture.PilotId));
        Assert.Equal((invoice.DueAt, nextPrice), (renewal.IssuedAt, renewal.AmountCents));
        fixture.Clock.UtcNow = DateTimeOffset.FromFileTime(renewal.DueAt);
        var following = Assert.Single(billing.OfficeInvoices(fixture.PilotId));
        Assert.Equal(renewal.DueAt, following.IssuedAt);
        Assert.Equal(office.Id, Assert.Single(storage.Offices(fixture.PilotId)).Id);
        Assert.Equal(1, wallet.Balance(fixture.PilotId, BillingDivision));
        Assert.Equal(
            [(-nextPrice, WalletEntryType.OfficeRentalFee), (-office.FeeCents, WalletEntryType.OfficeRentalFee)],
            wallet.Journal(fixture.PilotId, true, BillingDivision).Select(entry => (entry.AmountCents, entry.EntryType))
        );
    }

    [Fact]
    public async Task Version255BackfillsNpcOfficeBillsOnceWithoutChargingAnOpeningFee()
    {
        using Fixture fixture = new(liveWorld: true);
        var office = Rent(fixture);
        var services = fixture.Db.Services;
        var database = new WorldDatabase(fixture.Db.Path);
        long reservedId = Assert.Single(services.GetRequiredService<ICorporationBilling>().OfficeInvoices(fixture.PilotId)).Id + 10;
        long balance = services.GetRequiredService<ICorporationWallet>().Balance(fixture.PilotId, MasterDivision);
        await services.GetRequiredService<LiveWorld>().FlushAsync();
        services.Dispose();

        using (WorldDbContext old = new(database.Path))
        {
            old.Database.ExecuteSqlRaw(
                "DELETE FROM WorldUpwellOfficeInvoice; ALTER TABLE WorldCorporationOffice DROP COLUMN ImpoundedAt; PRAGMA user_version=255;"
            );
            old.Database.ExecuteSql($"UPDATE sqlite_sequence SET seq={reservedId} WHERE name='WorldAllianceBill'");
        }
        fixture.Clock.AdvanceWallTime(TimeSpan.FromDays(45));
        long migrationTime = fixture.Clock.Now;
        WorldInitialization.Initialize(database, fixture.Clock);
        fixture.Clock.AdvanceWallTime(TimeSpan.FromHours(1));
        WorldInitialization.Initialize(database, fixture.Clock);

        using var reopened = ServerServices.Build(database, fixture.Clock, liveWorld: true);
        var invoice = Assert.Single(reopened.GetRequiredService<ICorporationBilling>().OfficeInvoices(fixture.PilotId));
        Assert.Equal(reservedId + 1, invoice.Id);
        Assert.Equal(office.Id, invoice.OfficeId);
        Assert.Equal(database.Catalog.FindStation(StationId)!.OwnerId, invoice.CreditorId);
        Assert.Equal(office.FeeCents, invoice.AmountCents);
        Assert.Equal(migrationTime, invoice.IssuedAt);
        Assert.Equal(migrationTime + CorporationOfficeBillingRules.PeriodTicks, invoice.DueAt);
        Assert.Equal(balance, reopened.GetRequiredService<ICorporationWallet>().Balance(fixture.PilotId, MasterDivision));
        Assert.Equal(office, Assert.Single(reopened.GetRequiredService<ICorporationStorage>().Offices(fixture.PilotId)));
    }

    private static CorporationOffice Rent(Fixture fixture)
    {
        HomeStationTestData.Travel(fixture.Db, StationId);
        var storage = fixture.Db.Services.GetRequiredService<ICorporationStorage>();
        long price = storage.Quote(fixture.PilotId);
        AllianceBillingTests.Fund(fixture.Db, fixture.CorporationId, price + 9);
        return storage.Rent(fixture.PilotId, price);
    }
}
