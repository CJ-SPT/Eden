using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyChatHistory(long RoomId, ChatRoomKind RoomKind, ImmutableArray<ChatArchiveEntry> Entries);

    private void RegisterChatHistory() =>
        Register(
            new EconomyTable<SavedChatHistory, EconomyChatHistory>(
                "WorldChatHistory",
                row => new(row.RoomId, (long)row.RoomKind),
                row => new(row.RoomId, row.RoomKind, row.Entries),
                state =>
                    new()
                    {
                        RoomId = state.RoomId,
                        RoomKind = state.RoomKind,
                        Entries = state.Entries,
                    },
                ProjectChatHistory,
                "RoomId,RoomKind,Entries",
                reader => new(reader.GetInt64(1), (ChatRoomKind)reader.GetInt32(2), ChatHistorySchema.Read(reader.GetString(3))),
                state => new(state.RoomId, (long)state.RoomKind),
                primaryColumn: null
            )
        );

    private static void ProjectChatHistory(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyChatHistory>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var deleted = batch.Where(change => change.Value is null).Select(change => change.Key).ToArray();
            if (deleted.Length > 0)
            {
                string keys = JsonSerializer.Serialize(deleted);
                world.Database.ExecuteSql(
                    $"""
                    DELETE FROM WorldChatHistory WHERE (RoomId,RoomKind) IN
                        (SELECT json_extract(value,'$.Id'),json_extract(value,'$.Part') FROM json_each({keys}))
                    """
                );
            }
            var rows = batch.Select(change => change.Value).OfType<EconomyChatHistory>().ToArray();
            if (rows.Length > 0)
            {
                string json = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldChatHistory(RoomId,RoomKind,Entries)
                    SELECT json_extract(value,'$.RoomId'),json_extract(value,'$.RoomKind'),json_extract(value,'$.Entries')
                    FROM json_each({json}) WHERE 1
                    ON CONFLICT(RoomId,RoomKind) DO UPDATE SET Entries=excluded.Entries
                    """
                );
            }
        }
    }
}
