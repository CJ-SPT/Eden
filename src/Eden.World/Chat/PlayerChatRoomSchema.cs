using Eden.Data.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Chat;

internal static class PlayerChatRoomSchema
{
    internal const string Table = "WorldPlayerChatRoom";

    internal static void Configure(ModelBuilder model)
    {
        var room = model.Entity<SavedPlayerChatRoom>().ToTable(Table);
        room.HasKey(row => row.Id);
        room.HasIndex(row => row.OwnerId);
        room.HasIndex(row => row.NameKey);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldPlayerChatRoom(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, OwnerId INTEGER NOT NULL, Name TEXT NOT NULL, NameKey TEXT NOT NULL,
                Description TEXT NOT NULL, Motd TEXT NOT NULL, PasswordDigest TEXT,
                MembersOnly INTEGER NOT NULL, MembersByDefault INTEGER NOT NULL, AllowInvites INTEGER NOT NULL, Moderated INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldPlayerChatRoom_OwnerId ON WorldPlayerChatRoom(OwnerId);
            CREATE INDEX IF NOT EXISTS IX_WorldPlayerChatRoom_NameKey ON WorldPlayerChatRoom(NameKey);
            """
        );
}
