using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyStructureIndustryFee(int CorporationId, long GroupId, UpwellIndustryFeeKind Kind, long BasisPoints);

internal sealed partial class ResidentEconomy
{
    private void RegisterStructureIndustryFees() =>
        Register(
            new EconomyTable<SavedStructureIndustryFee, EconomyStructureIndustryFee>(
                "WorldStructureIndustryFee",
                row => IndustryFeeKey(row.CorporationId, row.GroupId, row.Kind),
                row => new(row.CorporationId, row.GroupId, row.Kind, row.BasisPoints),
                state => new SavedStructureIndustryFee
                {
                    CorporationId = state.CorporationId,
                    GroupId = state.GroupId,
                    Kind = state.Kind,
                    BasisPoints = state.BasisPoints,
                },
                ProjectStructureIndustryFees,
                "CorporationId,GroupId,Kind,BasisPoints",
                reader => new(reader.GetInt32(1), reader.GetInt64(2), (UpwellIndustryFeeKind)reader.GetInt32(3), reader.GetInt64(4)),
                state => IndustryFeeKey(state.CorporationId, state.GroupId, state.Kind),
                indexes: [new(nameof(SavedStructureIndustryFee.CorporationId), row => row.CorporationId)],
                changed: (_, _) => RefreshIndustryFacilities(),
                primaryColumn: null
            )
        );

    private static EconomyKey IndustryFeeKey(int corporationId, long groupId, UpwellIndustryFeeKind kind) =>
        new(corporationId, groupId, ((int)kind).ToString(CultureInfo.InvariantCulture));

    private static void ProjectStructureIndustryFees(
        WorldDbContext world,
        IReadOnlyList<EconomyChange<EconomyStructureIndustryFee>> changes
    )
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStructureIndustryFee
                WHERE EXISTS (SELECT 1 FROM json_each({removed})
                    WHERE CorporationId=json_extract(value,'$.Id') AND GroupId=json_extract(value,'$.Part')
                    AND Kind=CAST(json_extract(value,'$.Name') AS INTEGER))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldStructureIndustryFee(CorporationId,GroupId,Kind,BasisPoints)
                SELECT json_extract(value,'$.CorporationId'),json_extract(value,'$.GroupId'),
                    json_extract(value,'$.Kind'),json_extract(value,'$.BasisPoints')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(CorporationId,GroupId,Kind) DO UPDATE SET BasisPoints=excluded.BasisPoints
                """
            );
        }
    }
}
