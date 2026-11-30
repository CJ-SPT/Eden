namespace Eden.Gameplay.Corporations;

public sealed record CorporationBillPaymentRule(int BillTypeId, bool Enabled);

public sealed record CorporationBillPaymentSettings(int CorporationId, int DivisionKey, IReadOnlyList<CorporationBillPaymentRule> Rules);

public sealed record AllianceMaintenancePaymentRule(int AllianceId, bool Enabled);

public sealed record CorporationBillPaymentSnapshot(CorporationBillPaymentSettings Corporation, int? MaintenanceAllianceId)
{
    public bool MaintenanceEnabled { get; init; }
}

public interface ICorporationBilling
{
    CorporationBillPaymentSettings Read(long actorId);
    CorporationBillPaymentSnapshot ReadAutomaticPayment(long actorId);
    void Save(long actorId, CorporationBillPaymentSettings settings, AllianceMaintenancePaymentRule? maintenance = null);
    IReadOnlyList<CorporationOfficeInvoice> OfficeInvoices(long actorId, bool receivable = false);
    bool PayOfficeInvoice(long actorId, long billId, int divisionKey);
    IReadOnlyList<CorporationWarInvoice> WarInvoices(long actorId, bool alliance = false);
    bool PayWarInvoice(long actorId, long billId, int divisionKey, bool alliance = false);
}
