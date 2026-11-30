namespace Eden.Gameplay.Corporations;

public sealed record CorporationOfficeInvoice(
    long Id,
    long OfficeId,
    int DebtorId,
    int CreditorId,
    long StructureId,
    long IssuedAt,
    long DueAt,
    long AmountCents,
    long? PaidAt,
    long? PaidByOwnerId
);

public interface ICorporationOfficeBillingMaintenance
{
    void Advance(long now);
}

public static class CorporationOfficeBillingRules
{
    // Build 3662168 appConst.billTypeRentalBill, typeOfficeRental, and rentalPeriodOffice.
    public const int BillType = 2;
    public const int OfficeRentalType = 26;
    public const long PeriodTicks = 30 * TimeSpan.TicksPerDay;
}
