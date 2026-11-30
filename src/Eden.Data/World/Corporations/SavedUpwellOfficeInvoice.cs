namespace Eden.Data.World.Corporations;

internal sealed class SavedUpwellOfficeInvoice
{
    public long Id { get; set; }
    public long OfficeId { get; set; }
    public int DebtorId { get; set; }
    public int CreditorId { get; set; }
    public long StructureId { get; set; }
    public long IssuedAt { get; set; }
    public long DueAt { get; set; }
    public long AmountCents { get; set; }
    public long? PaidAt { get; set; }
    public long? PaidByOwnerId { get; set; }
    public long? ProcessedAt { get; set; }
}
