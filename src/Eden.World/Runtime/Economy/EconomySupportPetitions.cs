using System.Text.Json;
using Eden.Data.World.Support;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomySupportPetition(
    long Id,
    long OwnerAccountId,
    long PetitionerId,
    long? AssigneeId,
    int Queue,
    int Status,
    long CreatedAt,
    long ModifiedAt,
    string Content
);

internal sealed partial class ResidentEconomy
{
    private void RegisterSupportPetitions() =>
        Register(
            new EconomyTable<SavedSupportPetition, EconomySupportPetition>(
                "WorldSupportPetition",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.OwnerAccountId,
                        row.PetitionerId,
                        row.AssigneeId,
                        row.Queue,
                        row.Status,
                        row.CreatedAt,
                        row.ModifiedAt,
                        row.Content
                    ),
                state => new SavedSupportPetition
                {
                    Id = state.Id,
                    OwnerAccountId = state.OwnerAccountId,
                    PetitionerId = state.PetitionerId,
                    AssigneeId = state.AssigneeId,
                    Queue = state.Queue,
                    Status = state.Status,
                    CreatedAt = state.CreatedAt,
                    ModifiedAt = state.ModifiedAt,
                    Content = state.Content,
                },
                ProjectSupportPetitions,
                "Id,OwnerAccountId,PetitionerId,AssigneeId,Queue,Status,CreatedAt,ModifiedAt,Content",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetInt64(3),
                        reader.IsDBNull(4) ? null : reader.GetInt64(4),
                        reader.GetInt32(5),
                        reader.GetInt32(6),
                        reader.GetInt64(7),
                        reader.GetInt64(8),
                        reader.GetString(9)
                    ),
                state => new(state.Id),
                indexes:
                [
                    new(nameof(SavedSupportPetition.OwnerAccountId), row => row.OwnerAccountId),
                    new(nameof(SavedSupportPetition.AssigneeId), row => row.AssigneeId),
                    new(nameof(SavedSupportPetition.Status), row => row.Status),
                ],
                primaryColumn: "Id"
            )
        );

    private static void ProjectSupportPetitions(WorldDbContext world, IReadOnlyList<EconomyChange<EconomySupportPetition>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldSupportPetition WHERE Id IN (SELECT value FROM json_each({deleted}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldSupportPetition(Id,OwnerAccountId,PetitionerId,AssigneeId,Queue,Status,CreatedAt,ModifiedAt,Content)
                SELECT json_extract(value,'$.Id'),json_extract(value,'$.OwnerAccountId'),json_extract(value,'$.PetitionerId'),
                    json_extract(value,'$.AssigneeId'),json_extract(value,'$.Queue'),json_extract(value,'$.Status'),
                    json_extract(value,'$.CreatedAt'),json_extract(value,'$.ModifiedAt'),json_extract(value,'$.Content')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET AssigneeId=excluded.AssigneeId, Queue=excluded.Queue, Status=excluded.Status,
                    ModifiedAt=excluded.ModifiedAt, Content=excluded.Content
                """
            );
        }
    }
}
