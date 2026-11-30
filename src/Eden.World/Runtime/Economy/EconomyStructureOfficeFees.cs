using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyStructureOfficeFee(int CorporationId, long GroupId, long Isk);

internal sealed partial class ResidentEconomy
{
    private void RegisterStructureOfficeFees() =>
        Register(
            new EconomyTable<SavedStructureOfficeFee, EconomyStructureOfficeFee>(
                "WorldStructureOfficeFee",
                row => new(row.CorporationId, row.GroupId),
                row => new(row.CorporationId, row.GroupId, row.Isk),
                state => new SavedStructureOfficeFee
                {
                    CorporationId = state.CorporationId,
                    GroupId = state.GroupId,
                    Isk = state.Isk,
                },
                ProjectStructureOfficeFees,
                "CorporationId,GroupId,Isk",
                reader => new(reader.GetInt32(1), reader.GetInt64(2), reader.GetInt64(3)),
                state => new(state.CorporationId, state.GroupId),
                indexes: [new(nameof(SavedStructureOfficeFee.CorporationId), row => row.CorporationId)],
                primaryColumn: null
            )
        );

    private static void ProjectStructureOfficeFees(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyStructureOfficeFee>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStructureOfficeFee
                WHERE EXISTS (SELECT 1 FROM json_each({removed})
                    WHERE CorporationId=json_extract(value,'$.Id') AND GroupId=json_extract(value,'$.Part'))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureOfficeFee(CorporationId,GroupId,Isk)
                SELECT json_extract(value,'$.CorporationId'),json_extract(value,'$.GroupId'),json_extract(value,'$.Isk')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(CorporationId,GroupId) DO UPDATE SET Isk=excluded.Isk
                """
            );
        }
    }
}
