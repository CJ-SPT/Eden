using System.Text.Json;
using Eden.Data.World.Combat.Npcs;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyDynamicBounty(int SystemId, long PeriodStartedAt, int OutputMillionths, long PaidCents, long LossCents);

    private void RegisterDynamicBounties() =>
        Register(
            new EconomyTable<SavedDynamicBounty, EconomyDynamicBounty>(
                "WorldDynamicBounty",
                row => new(row.SystemId),
                row => new(row.SystemId, row.PeriodStartedAt, row.OutputMillionths, row.PaidCents, row.LossCents),
                row =>
                    new()
                    {
                        SystemId = row.SystemId,
                        PeriodStartedAt = row.PeriodStartedAt,
                        OutputMillionths = row.OutputMillionths,
                        PaidCents = row.PaidCents,
                        LossCents = row.LossCents,
                    },
                ProjectDynamicBounties,
                "SystemId,PeriodStartedAt,OutputMillionths,PaidCents,LossCents",
                reader => new(reader.GetInt32(1), reader.GetInt64(2), reader.GetInt32(3), reader.GetInt64(4), reader.GetInt64(5)),
                row => new(row.SystemId),
                primaryColumn: "SystemId"
            )
        );

    private static void ProjectDynamicBounties(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyDynamicBounty>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length > 0)
            {
                string ids = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldDynamicBounty WHERE SystemId IN (SELECT value FROM json_each({ids}))");
            }
            var rows = batch.Select(change => change.Value).OfType<EconomyDynamicBounty>().ToArray();
            if (rows.Length > 0)
            {
                string json = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldDynamicBounty(SystemId,PeriodStartedAt,OutputMillionths,PaidCents,LossCents)
                    SELECT json_extract(value,'$.SystemId'),json_extract(value,'$.PeriodStartedAt'),
                        json_extract(value,'$.OutputMillionths'),json_extract(value,'$.PaidCents'),json_extract(value,'$.LossCents')
                    FROM json_each({json}) WHERE 1
                    ON CONFLICT(SystemId) DO UPDATE SET PeriodStartedAt=excluded.PeriodStartedAt,OutputMillionths=excluded.OutputMillionths,
                        PaidCents=excluded.PaidCents,LossCents=excluded.LossCents
                    """
                );
            }
        }
    }
}
