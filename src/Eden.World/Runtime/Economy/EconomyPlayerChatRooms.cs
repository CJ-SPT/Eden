using System.Text.Json;
using Eden.Data.World.Chat;
using Eden.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyPlayerChatRoom(
    long Id,
    long OwnerId,
    string Name,
    string NameKey,
    string Description,
    string Motd,
    string? PasswordDigest,
    bool MembersOnly,
    bool MembersByDefault,
    bool AllowInvites,
    bool Moderated
);

internal sealed partial class ResidentEconomy
{
    private void RegisterPlayerChatRooms() =>
        Register(
            new EconomyTable<SavedPlayerChatRoom, EconomyPlayerChatRoom>(
                PlayerChatRoomSchema.Table,
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.OwnerId,
                        row.Name,
                        row.NameKey,
                        row.Description,
                        row.Motd,
                        row.PasswordDigest,
                        row.MembersOnly,
                        row.MembersByDefault,
                        row.AllowInvites,
                        row.Moderated
                    ),
                state => new SavedPlayerChatRoom
                {
                    Id = state.Id,
                    OwnerId = state.OwnerId,
                    Name = state.Name,
                    NameKey = state.NameKey,
                    Description = state.Description,
                    Motd = state.Motd,
                    PasswordDigest = state.PasswordDigest,
                    MembersOnly = state.MembersOnly,
                    MembersByDefault = state.MembersByDefault,
                    AllowInvites = state.AllowInvites,
                    Moderated = state.Moderated,
                },
                ProjectPlayerChatRooms,
                "Id,OwnerId,Name,NameKey,Description,Motd,PasswordDigest,MembersOnly,MembersByDefault,AllowInvites,Moderated",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetString(3),
                        reader.GetString(4),
                        reader.GetString(5),
                        reader.GetString(6),
                        reader.IsDBNull(7) ? null : reader.GetString(7),
                        reader.GetBoolean(8),
                        reader.GetBoolean(9),
                        reader.GetBoolean(10),
                        reader.GetBoolean(11)
                    ),
                state => new(state.Id),
                indexes: [new("OwnerId", row => row.OwnerId), new("NameKey", row => row.NameKey)],
                rowIdIsKey: true
            )
        );

    private static void ProjectPlayerChatRooms(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyPlayerChatRoom>> changes)
    {
        foreach (var batch in changes.Where(change => change.Value is null).Chunk(ProjectionBatchSize))
        {
            string ids = JsonSerializer.Serialize(batch.Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldPlayerChatRoom WHERE Id IN (SELECT value FROM json_each({ids}))");
        }
        foreach (var batch in changes.Where(change => change.Value is not null).Select(change => change.Value).Chunk(ProjectionBatchSize))
        {
            string rows = JsonSerializer.Serialize(batch);
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldPlayerChatRoom(
                    Id,OwnerId,Name,NameKey,Description,Motd,PasswordDigest,MembersOnly,MembersByDefault,AllowInvites,Moderated)
                SELECT json_extract(value,'$.Id'), json_extract(value,'$.OwnerId'), json_extract(value,'$.Name'),
                    json_extract(value,'$.NameKey'), json_extract(value,'$.Description'), json_extract(value,'$.Motd'),
                    json_extract(value,'$.PasswordDigest'), json_extract(value,'$.MembersOnly'), json_extract(value,'$.MembersByDefault'),
                    json_extract(value,'$.AllowInvites'), json_extract(value,'$.Moderated')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET
                    Name=excluded.Name, NameKey=excluded.NameKey, Description=excluded.Description, Motd=excluded.Motd,
                    PasswordDigest=excluded.PasswordDigest, MembersOnly=excluded.MembersOnly, MembersByDefault=excluded.MembersByDefault,
                    AllowInvites=excluded.AllowInvites, Moderated=excluded.Moderated
                """
            );
        }
    }
}
