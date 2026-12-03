using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Chat;

internal static class ChatHistorySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var history = model.Entity<SavedChatHistory>().ToTable("WorldChatHistory");
        history.HasKey(row => new { row.RoomId, row.RoomKind });
        history.Property(row => row.Entries).HasConversion(entries => Write(entries), json => Read(json));
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldChatHistory(
                RoomId INTEGER NOT NULL, RoomKind INTEGER NOT NULL, Entries TEXT NOT NULL,
                PRIMARY KEY(RoomId, RoomKind));
            """
        );

    private static string Write(ImmutableArray<ChatArchiveEntry> entries) => JsonSerializer.Serialize(entries);

    internal static ImmutableArray<ChatArchiveEntry> Read(string json) =>
        JsonSerializer.Deserialize<ImmutableArray<ChatArchiveEntry>>(json);
}
