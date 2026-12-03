using System.Text.Json;
using Eden.Data.World.Chat;
using Eden.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyPlayerAbuseReport(
        long Id,
        long ReporterAccountId,
        long ReporterPilotId,
        long TargetPilotId,
        int Kind,
        long SubmittedAt,
        string Comments,
        string? ChatChannel,
        string? ChatTime,
        string? ChatContent
    );

    private void RegisterPlayerAbuseReports() =>
        Register(
            new EconomyTable<SavedPlayerAbuseReport, EconomyPlayerAbuseReport>(
                PlayerAbuseReportSchema.Table,
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.ReporterAccountId,
                        row.ReporterPilotId,
                        row.TargetPilotId,
                        row.Kind,
                        row.SubmittedAt,
                        row.Comments,
                        row.ChatChannel,
                        row.ChatTime,
                        row.ChatContent
                    ),
                row =>
                    new()
                    {
                        Id = row.Id,
                        ReporterAccountId = row.ReporterAccountId,
                        ReporterPilotId = row.ReporterPilotId,
                        TargetPilotId = row.TargetPilotId,
                        Kind = row.Kind,
                        SubmittedAt = row.SubmittedAt,
                        Comments = row.Comments,
                        ChatChannel = row.ChatChannel,
                        ChatTime = row.ChatTime,
                        ChatContent = row.ChatContent,
                    },
                ProjectPlayerAbuseReports,
                "Id,ReporterAccountId,ReporterPilotId,TargetPilotId,Kind,SubmittedAt,Comments,ChatChannel,ChatTime,ChatContent",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetInt64(3),
                        reader.GetInt64(4),
                        reader.GetInt32(5),
                        reader.GetInt64(6),
                        reader.GetString(7),
                        reader.IsDBNull(8) ? null : reader.GetString(8),
                        reader.IsDBNull(9) ? null : reader.GetString(9),
                        reader.IsDBNull(10) ? null : reader.GetString(10)
                    ),
                row => new(row.Id),
                indexes: [new(nameof(SavedPlayerAbuseReport.ReporterAccountId), row => row.ReporterAccountId)]
            )
        );

    private static void ProjectPlayerAbuseReports(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyPlayerAbuseReport>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string ids = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldPlayerAbuseReport WHERE Id IN (SELECT value FROM json_each({ids}))");
            }
            var rows = batch.Select(change => change.Value).OfType<EconomyPlayerAbuseReport>().ToArray();
            if (rows.Length != 0)
            {
                string json = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldPlayerAbuseReport(
                        Id,ReporterAccountId,ReporterPilotId,TargetPilotId,Kind,SubmittedAt,Comments,ChatChannel,ChatTime,ChatContent)
                    SELECT json_extract(value,'$.Id'),json_extract(value,'$.ReporterAccountId'),
                        json_extract(value,'$.ReporterPilotId'),json_extract(value,'$.TargetPilotId'),json_extract(value,'$.Kind'),
                        json_extract(value,'$.SubmittedAt'),json_extract(value,'$.Comments'),json_extract(value,'$.ChatChannel'),
                        json_extract(value,'$.ChatTime'),json_extract(value,'$.ChatContent')
                    FROM json_each({json}) WHERE 1 ON CONFLICT(Id) DO NOTHING
                    """
                );
            }
        }
    }
}
