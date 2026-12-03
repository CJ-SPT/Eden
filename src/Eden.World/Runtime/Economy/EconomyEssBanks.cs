using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EssBankRow(
        int SystemId,
        long? AutopayAt,
        long MainCents,
        ImmutableDictionary<long, long> Contributors,
        ImmutableArray<EssTheft> Thefts
    );

    private void RegisterEssBanks() =>
        Register(
            new EconomyTable<SavedEssBank, EssBankRow>(
                "WorldEssBank",
                row => new(row.SystemId),
                row => new(row.SystemId, row.AutopayAt, row.MainCents, row.Contributors, row.Thefts),
                row =>
                    new()
                    {
                        SystemId = row.SystemId,
                        AutopayAt = row.AutopayAt,
                        MainCents = row.MainCents,
                        Contributors = row.Contributors,
                        Thefts = row.Thefts,
                    },
                ProjectEssBanks,
                "SystemId,AutopayAt,MainCents,Contributors,Thefts",
                row =>
                    new(
                        row.GetInt32(1),
                        row.IsDBNull(2) ? null : row.GetInt64(2),
                        row.GetInt64(3),
                        JsonSerializer.Deserialize<ImmutableDictionary<long, long>>(row.GetString(4))!,
                        JsonSerializer.Deserialize<ImmutableArray<EssTheft>>(row.GetString(5))
                    ),
                row => new(row.SystemId),
                primaryColumn: "SystemId"
            )
        );

    private static void ProjectEssBanks(WorldDbContext world, IReadOnlyList<EconomyChange<EssBankRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(c => c.Value is null).Select(c => c.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(c => c.Value).OfType<EssBankRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldEssBank WHERE SystemId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldEssBank(SystemId,AutopayAt,MainCents,Contributors,Thefts)
                SELECT value->>'$.SystemId',value->>'$.AutopayAt',value->>'$.MainCents',value->>'$.Contributors',value->>'$.Thefts'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(SystemId) DO UPDATE SET AutopayAt=excluded.AutopayAt,
                    MainCents=excluded.MainCents,Contributors=excluded.Contributors,Thefts=excluded.Thefts;
                """
            );
        }
    }
}
