using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EssReserveRow(
        int SystemId,
        long Cents,
        int Total,
        int Remaining,
        long LastPulseAt,
        long? NextPulseAt,
        ImmutableArray<EssTheft> Thefts
    );

    private void RegisterEssReserves() =>
        Register(
            new EconomyTable<SavedEssReserve, EssReserveRow>(
                "WorldEssReserve",
                row => new(row.SystemId),
                row => new(row.SystemId, row.Cents, row.Total, row.Remaining, row.LastPulseAt, row.NextPulseAt, row.Thefts),
                row =>
                    new()
                    {
                        SystemId = row.SystemId,
                        Cents = row.Cents,
                        Total = row.Total,
                        Remaining = row.Remaining,
                        LastPulseAt = row.LastPulseAt,
                        NextPulseAt = row.NextPulseAt,
                        Thefts = row.Thefts,
                    },
                ProjectEssReserves,
                "SystemId,Cents,Total,Remaining,LastPulseAt,NextPulseAt,Thefts",
                row =>
                    new(
                        row.GetInt32(1),
                        row.GetInt64(2),
                        row.GetInt32(3),
                        row.GetInt32(4),
                        row.GetInt64(5),
                        row.IsDBNull(6) ? null : row.GetInt64(6),
                        JsonSerializer.Deserialize<ImmutableArray<EssTheft>>(row.GetString(7))
                    ),
                row => new(row.SystemId),
                primaryColumn: "SystemId"
            )
        );

    private static void ProjectEssReserves(WorldDbContext world, IReadOnlyList<EconomyChange<EssReserveRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(c => c.Value is null).Select(c => c.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(c => c.Value).OfType<EssReserveRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldEssReserve WHERE SystemId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldEssReserve(SystemId,Cents,Total,Remaining,LastPulseAt,NextPulseAt,Thefts)
                SELECT value->>'$.SystemId',value->>'$.Cents',value->>'$.Total',value->>'$.Remaining',
                    value->>'$.LastPulseAt',value->>'$.NextPulseAt',value->>'$.Thefts'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(SystemId) DO UPDATE SET Cents=excluded.Cents,
                    Total=excluded.Total,Remaining=excluded.Remaining,LastPulseAt=excluded.LastPulseAt,
                    NextPulseAt=excluded.NextPulseAt,Thefts=excluded.Thefts;
                """
            );
        }
    }
}
