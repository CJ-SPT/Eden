using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyUpwellOfficeInvoice(
    long Id,
    long OfficeId,
    int DebtorId,
    int CreditorId,
    long StructureId,
    long IssuedAt,
    long DueAt,
    long AmountCents,
    long? PaidAt,
    long? PaidByOwnerId,
    long? ProcessedAt
);

internal sealed partial class ResidentEconomy
{
    private void RegisterUpwellOfficeInvoices() =>
        Register(
            new EconomyTable<SavedUpwellOfficeInvoice, EconomyUpwellOfficeInvoice>(
                "WorldUpwellOfficeInvoice",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.OfficeId,
                        row.DebtorId,
                        row.CreditorId,
                        row.StructureId,
                        row.IssuedAt,
                        row.DueAt,
                        row.AmountCents,
                        row.PaidAt,
                        row.PaidByOwnerId,
                        row.ProcessedAt
                    ),
                state => new SavedUpwellOfficeInvoice
                {
                    Id = state.Id,
                    OfficeId = state.OfficeId,
                    DebtorId = state.DebtorId,
                    CreditorId = state.CreditorId,
                    StructureId = state.StructureId,
                    IssuedAt = state.IssuedAt,
                    DueAt = state.DueAt,
                    AmountCents = state.AmountCents,
                    PaidAt = state.PaidAt,
                    PaidByOwnerId = state.PaidByOwnerId,
                    ProcessedAt = state.ProcessedAt,
                },
                ProjectUpwellOfficeInvoices,
                "Id,OfficeId,DebtorId,CreditorId,StructureId,IssuedAt,DueAt,AmountCents,PaidAt,PaidByOwnerId,ProcessedAt",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetInt32(3),
                        reader.GetInt32(4),
                        reader.GetInt64(5),
                        reader.GetInt64(6),
                        reader.GetInt64(7),
                        reader.GetInt64(8),
                        reader.IsDBNull(9) ? null : reader.GetInt64(9),
                        reader.IsDBNull(10) ? null : reader.GetInt64(10),
                        reader.IsDBNull(11) ? null : reader.GetInt64(11)
                    ),
                state => new(state.Id),
                indexes:
                [
                    new(nameof(SavedUpwellOfficeInvoice.OfficeId), state => state.OfficeId),
                    new(nameof(SavedUpwellOfficeInvoice.DebtorId), state => state.DebtorId),
                    new(nameof(SavedUpwellOfficeInvoice.CreditorId), state => state.CreditorId),
                    new(nameof(SavedUpwellOfficeInvoice.StructureId), state => state.StructureId),
                    new(nameof(SavedUpwellOfficeInvoice.ProcessedAt), state => state.ProcessedAt),
                ],
                primaryColumn: "Id"
            )
        );

    private static void ProjectUpwellOfficeInvoices(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyUpwellOfficeInvoice>> changes)
    {
        // Close the prior invoice before installing a replacement in the unique active slot.
        foreach (var batch in changes.OrderBy(change => change.Value is { ProcessedAt: null }).Chunk(ProjectionBatchSize))
        {
            string ids = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldUpwellOfficeInvoice WHERE Id IN (SELECT value FROM json_each({ids}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldUpwellOfficeInvoice(
                    Id,OfficeId,DebtorId,CreditorId,StructureId,IssuedAt,DueAt,AmountCents,PaidAt,PaidByOwnerId,ProcessedAt)
                SELECT
                    json_extract(value,'$.Id'), json_extract(value,'$.OfficeId'), json_extract(value,'$.DebtorId'),
                    json_extract(value,'$.CreditorId'), json_extract(value,'$.StructureId'), json_extract(value,'$.IssuedAt'),
                    json_extract(value,'$.DueAt'), json_extract(value,'$.AmountCents'), json_extract(value,'$.PaidAt'),
                    json_extract(value,'$.PaidByOwnerId'), json_extract(value,'$.ProcessedAt')
                FROM json_each({rows}) WHERE 1 ORDER BY key
                ON CONFLICT(Id) DO UPDATE SET
                    PaidAt=excluded.PaidAt,PaidByOwnerId=excluded.PaidByOwnerId,ProcessedAt=excluded.ProcessedAt
                """
            );
        }
    }
}
