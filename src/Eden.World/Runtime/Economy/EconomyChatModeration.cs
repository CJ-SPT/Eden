using System.Text.Json;
using Eden.Data.World.Chat;
using Eden.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record ChatModerationRow(long RoomId, string PoliciesJson);

    private void RegisterChatModeration() =>
        Register(
            new EconomyTable<SavedChatModeration, ChatModerationRow>(
                ChatModerationSchema.Table,
                row => new(row.RoomId),
                row => new(row.RoomId, row.PoliciesJson),
                row => new SavedChatModeration { RoomId = row.RoomId, PoliciesJson = row.PoliciesJson },
                ProjectChatModeration,
                "RoomId,PoliciesJson",
                reader => new(reader.GetInt64(1), reader.GetString(2)),
                row => new(row.RoomId),
                primaryColumn: "RoomId"
            )
        );

    private static void ProjectChatModeration(WorldDbContext world, IReadOnlyList<EconomyChange<ChatModerationRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldChatModeration WHERE RoomId IN (SELECT value FROM json_each({deleted}))");
            string saved = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<ChatModerationRow>());
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldChatModeration(RoomId,PoliciesJson)
                SELECT json_extract(value,'$.RoomId'),json_extract(value,'$.PoliciesJson') FROM json_each({saved}) WHERE 1
                ON CONFLICT(RoomId) DO UPDATE SET PoliciesJson=excluded.PoliciesJson
                """
            );
        }
    }
}
