using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

[Injectable]
internal sealed class CorporationBillingStore(WorldDatabase database, TimeProvider clock, UpwellOfficeBillingStore officeBilling)
    : ICorporationBilling
{
    public IReadOnlyList<CorporationOfficeInvoice> OfficeInvoices(long actorId, bool receivable = false)
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        officeBilling.AdvanceForPilot(actorId, now);
        return WorldActionScope.Inspect(
            database,
            world => UpwellOfficeBillingStore.Invoices(world, Authorize(world, actorId, false).Id, receivable, now)
        );
    }

    public bool PayOfficeInvoice(long actorId, long billId, int divisionKey)
    {
        CorporationWalletRules.CheckKey(divisionKey);
        var resident = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Office bills require an active resident world.");
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        officeBilling.AdvanceForPilot(actorId, now);
        using var world = resident.Economy.Begin(TransactionParticipants.None);
        var corporation = Authorize(world, actorId, true);
        if (!UpwellOfficeBillingStore.PayInvoice(world, actorId, corporation, billId, divisionKey, now))
        {
            return false;
        }
        world.Commit();
        return true;
    }

    public IReadOnlyList<CorporationWarInvoice> WarInvoices(long actorId, bool alliance = false)
    {
        var resident = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("War bills require an active resident world.");
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        return resident.Economy.Inspect<IReadOnlyList<CorporationWarInvoice>>(world =>
        {
            var corporation = Authorize(world, actorId, false);
            int debtor = corporation.Id;
            int payer = corporation.Id;
            if (alliance)
            {
                debtor = world.Set<SavedAllianceMember>().Find(corporation.Id)?.AllianceId ?? 0;
                if (world.Set<SavedAlliance>().Find(debtor) is not { ClosedAt: null } owner)
                {
                    throw new InvalidDataException("Alliance financial access is required for bills.");
                }
                if (owner.ExecutorCorporationId is not int executor)
                {
                    return [];
                }
                payer = executor;
            }
            return CorporationWarStore.Invoices(world, payer, now).Where(invoice => invoice.DebtorId == debtor).ToArray();
        });
    }

    public bool PayWarInvoice(long actorId, long billId, int divisionKey, bool alliance = false)
    {
        CorporationWalletRules.CheckKey(divisionKey);
        var resident = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("War bills require an active resident world.");
        using var world = resident.Economy.Begin(TransactionParticipants.None);
        _ = Authorize(world, actorId, true);
        if (!CorporationWarStore.PayInvoice(world, actorId, billId, divisionKey, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(), alliance))
        {
            return false;
        }
        world.Commit();
        return true;
    }

    public CorporationBillPaymentSettings Read(long actorId)
    {
        var snapshot = ReadAutomaticPayment(actorId);
        return snapshot.MaintenanceAllianceId.HasValue
            ? snapshot.Corporation with
            {
                Rules = [.. snapshot.Corporation.Rules, new(AllianceBillingRules.MaintenanceBillType, snapshot.MaintenanceEnabled)],
            }
            : snapshot.Corporation;
    }

    public CorporationBillPaymentSnapshot ReadAutomaticPayment(long actorId)
    {
        return WorldActionScope.Inspect<CorporationBillPaymentSnapshot>(
            database,
            world =>
            {
                var corporation = Authorize(world, actorId, false);
                var settings = Saved(world, corporation.Id);
                var alliance = MaintenanceAlliance(world, corporation.Id);
                // Preserve the disabled catalogue entry for standalone corporations and older wallet clients.
                var rules = BillTypes()
                    .Where(id => alliance is null || id != AllianceBillingRules.MaintenanceBillType)
                    .Select(id => new CorporationBillPaymentRule(
                        id,
                        id != AllianceBillingRules.MaintenanceBillType && settings?.Rules.Any(r => r.BillTypeId == id && r.Enabled) == true
                    ));
                return new CorporationBillPaymentSnapshot(
                    new(corporation.Id, settings?.DivisionKey ?? CorporationWalletRules.MasterKey, rules.ToArray()),
                    alliance?.Id
                )
                {
                    MaintenanceEnabled = alliance?.AutomaticMaintenancePayment == true,
                };
            }
        );
    }

    public void Save(long actorId, CorporationBillPaymentSettings settings, AllianceMaintenancePaymentRule? maintenance = null)
    {
        CorporationWalletRules.CheckKey(settings.DivisionKey);
        officeBilling.AdvanceForPilot(actorId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        using WorldActionScope transaction = new(database, TransactionParticipants.None);
        var world = transaction.World;
        var corporation = Authorize(world, actorId, true);
        var billTypes = BillTypes();
        if (
            settings.CorporationId != corporation.Id
            || settings.Rules.Select(r => r.BillTypeId).Distinct().Count() != settings.Rules.Count
            || settings.Rules.Any(r => !billTypes.Contains(r.BillTypeId))
        )
        {
            throw new InvalidDataException("Choose your corporation and known bill types.");
        }
        if (!CorporationWalletRules.CanTake(CorporationRoleStore.Effective(world, actorId, corporation).Roles, settings.DivisionKey))
        {
            throw new InvalidDataException("Withdrawal access is required for the automatic payment division.");
        }
        var legacyRule = settings.Rules.SingleOrDefault(rule => rule.BillTypeId == AllianceBillingRules.MaintenanceBillType);
        if (maintenance is not null || legacyRule is not null)
        {
            var alliance = MaintenanceAlliance(world, corporation.Id);
            if (maintenance is not null && alliance?.Id != maintenance.AllianceId || alliance is null && legacyRule?.Enabled == true)
            {
                throw new InvalidDataException("Choose the alliance your corporation currently executes.");
            }
            if (alliance is not null)
            {
                alliance.AutomaticMaintenancePayment = maintenance?.Enabled ?? legacyRule!.Enabled;
            }
        }
        Store(
            world,
            settings with
            {
                Rules = settings.Rules.Where(rule => rule.BillTypeId != AllianceBillingRules.MaintenanceBillType).ToArray(),
            }
        );
        transaction.Commit();
    }

    private static SavedAlliance? MaintenanceAlliance(WorldAction world, int corporationId) =>
        world.Set<SavedAllianceMember>().Find(corporationId) is { } member
        && world.Set<SavedAlliance>().Find(member.AllianceId) is { ClosedAt: null } alliance
        && alliance.ExecutorCorporationId == corporationId
            ? alliance
            : null;

    internal static CorporationBillPaymentSettings? Saved(WorldAction world, int corporation) =>
        world.Set<SavedCorporationBillPaymentSettings>().Find(corporation) is { } row
            ? JsonSerializer.Deserialize<CorporationBillPaymentSettings>(row.DataJson)
            : null;

    internal static bool DefaultAllianceMaintenance(WorldAction world, long actorId)
    {
        var corporation = Authorize(world, actorId, true);
        int division = Saved(world, corporation.Id)?.DivisionKey ?? CorporationWalletRules.MasterKey;
        if (
            MaintenanceAlliance(world, corporation.Id) is { AutomaticMaintenancePayment: null } alliance
            && CorporationWalletRules.CanTake(CorporationRoleStore.Effective(world, actorId, corporation).Roles, division)
        )
        {
            alliance.AutomaticMaintenancePayment = true;
            return true;
        }
        return false;
    }

    private static void Store(WorldAction world, CorporationBillPaymentSettings settings)
    {
        var saved =
            world.Set<SavedCorporationBillPaymentSettings>().Find(settings.CorporationId)
            ?? world.Add(new SavedCorporationBillPaymentSettings { CorporationId = settings.CorporationId }).Entity;
        saved.DataJson = JsonSerializer.Serialize(settings);
    }

    private int[] BillTypes()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return catalog.Records(CatalogData.Client.Billtypes).Keys.Select(id => checked((int)id)).Order().ToArray();
    }

    private static SavedCorporation Authorize(WorldAction world, long actorId, bool write)
    {
        var corporation = CorporationRoleStore.Current(world, actorId);
        var required = write ? CorporationRole.Accountant : CorporationRole.Accountant | CorporationRole.JuniorAccountant;
        if (!CorporationRoleStore.Has(world, actorId, corporation, required))
        {
            throw new InvalidDataException("Corporation financial access is required for bills.");
        }
        return corporation;
    }
}
