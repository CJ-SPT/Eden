using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyStructureMarketFee(int CorporationId, long GroupId, long BasisPoints);

internal sealed partial class ResidentEconomy
{
    private void RegisterStructureMarketFees() =>
        Register(
            new EconomyTable<SavedStructureMarketFee, EconomyStructureMarketFee>(
                "WorldStructureMarketFee",
                row => new(row.CorporationId, row.GroupId),
                row => new(row.CorporationId, row.GroupId, row.BasisPoints),
                state => new SavedStructureMarketFee
                {
                    CorporationId = state.CorporationId,
                    GroupId = state.GroupId,
                    BasisPoints = state.BasisPoints,
                },
                ProjectStructureMarketFees,
                "CorporationId,GroupId,BasisPoints",
                reader => new(reader.GetInt32(1), reader.GetInt64(2), reader.GetInt64(3)),
                state => new(state.CorporationId, state.GroupId),
                indexes: [new(nameof(SavedStructureMarketFee.CorporationId), row => row.CorporationId)],
                primaryColumn: null
            )
        );

    private static void ProjectStructureMarketFees(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyStructureMarketFee>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStructureMarketFee
                WHERE EXISTS (SELECT 1 FROM json_each({removed})
                    WHERE CorporationId=json_extract(value,'$.Id') AND GroupId=json_extract(value,'$.Part'))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureMarketFee(CorporationId,GroupId,BasisPoints)
                SELECT json_extract(value,'$.CorporationId'),json_extract(value,'$.GroupId'),json_extract(value,'$.BasisPoints')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(CorporationId,GroupId) DO UPDATE SET BasisPoints=excluded.BasisPoints
                """
            );
        }
    }
}
