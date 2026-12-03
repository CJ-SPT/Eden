using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record AccountFeedbackRow(long AccountId, bool Positive, string? Comment, long UpdatedAt);

    private void RegisterAccountFeedback() =>
        Register(
            new EconomyTable<SavedAccountFeedback, AccountFeedbackRow>(
                AccountFeedbackSchema.Table,
                row => new(row.AccountId),
                row => new(row.AccountId, row.Positive, row.Comment, row.UpdatedAt),
                row =>
                    new()
                    {
                        AccountId = row.AccountId,
                        Positive = row.Positive,
                        Comment = row.Comment,
                        UpdatedAt = row.UpdatedAt,
                    },
                ProjectAccountFeedback,
                "AccountId,Positive,Comment,UpdatedAt",
                reader =>
                    new(reader.GetInt64(1), reader.GetBoolean(2), reader.IsDBNull(3) ? null : reader.GetString(3), reader.GetInt64(4)),
                row => new(row.AccountId),
                primaryColumn: "AccountId"
            )
        );

    private static void ProjectAccountFeedback(WorldDbContext world, IReadOnlyList<EconomyChange<AccountFeedbackRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldAccountFeedback WHERE AccountId IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<AccountFeedbackRow>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldAccountFeedback(AccountId,Positive,Comment,UpdatedAt)
                SELECT json_extract(value,'$.AccountId'),json_extract(value,'$.Positive'),
                    json_extract(value,'$.Comment'),json_extract(value,'$.UpdatedAt')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(AccountId) DO UPDATE SET Positive=excluded.Positive,Comment=excluded.Comment,UpdatedAt=excluded.UpdatedAt
                """
            );
        }
    }
}
