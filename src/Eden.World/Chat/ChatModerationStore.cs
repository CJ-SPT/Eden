using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Chat;
using Eden.Gameplay.Chat;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Chat;

[Injectable]
internal sealed class ChatModerationStore(WorldDatabase database) : IChatModerationStore
{
    private ResidentEconomy Economy =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Chat moderation requires the resident world.");

    public IReadOnlyList<ChatRoomModeration> ReadAll(long now) =>
        Economy.Inspect(world =>
            world
                .Set<SavedChatModeration>()
                .AsEnumerable()
                .SelectMany(Policies)
                .Select(policy => policy.Prune(now))
                .Where(policy => !policy.IsEmpty())
                .ToArray()
        );

    public IReadOnlyList<StaffChatMute> ReadStaffMutes(long now) =>
        LiveWorld
            .Find(database.Path)
            ?.Economy.Inspect(world =>
                world.Set<SavedStaffChatMutes>().AsEnumerable().SelectMany(StaffMutes).Where(mute => mute.Until > now).ToArray()
            )
        ?? [];

    public void SaveStaffMute(StaffChatMute mute, long now)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        var room = mute.Room;
        if (room.Kind == ChatRoomKind.Player && world.Set<SavedPlayerChatRoom>().Find(room.Id) is null)
        {
            throw new InvalidDataException("This channel is unavailable.");
        }
        var saved = world.Set<SavedStaffChatMutes>().Find(room.Id, (int)room.Kind);
        var current = StaffMutes(saved).Where(entry => entry.Until > now && entry.PilotId != mute.PilotId).ToList();
        if (mute.Until > now)
        {
            current.Add(mute);
        }
        if (current.Count > 0)
        {
            saved ??= world.Add(new SavedStaffChatMutes { RoomId = room.Id, Kind = room.Kind }).Entity;
            saved.MutesJson = JsonSerializer.Serialize(current);
        }
        else if (saved is not null)
        {
            world.Remove(saved);
        }
        world.Commit();
    }

    public void Save(ChatRoom room, IReadOnlyList<ChatRoomModeration> changes, long now)
    {
        using var world = Economy.Begin(TransactionParticipants.None);
        if (world.Set<SavedPlayerChatRoom>().Find(room.Id) is not { } channel)
        {
            throw new InvalidDataException("This channel is unavailable.");
        }
        var saved = world.Set<SavedChatModeration>().Find(room.Id);
        var policies = Policies(saved)
            .Select(policy => policy.Prune(now))
            .Where(policy => !policy.IsEmpty())
            .ToDictionary(policy => policy.Target);
        bool ownershipChanged = changes.Any(change =>
            change.FounderAffiliationChanged
            || change.Affiliation == ChatRoomAffiliation.Owner
            || policies.GetValueOrDefault(change.Target)?.Affiliation == ChatRoomAffiliation.Owner
        );
        bool hadActiveOwner = ownershipChanged && HasActiveOwner(world, channel.OwnerId, policies);
        foreach (var change in changes)
        {
            if (change.Affiliation is ChatRoomAffiliation.Owner or ChatRoomAffiliation.Admin && !ActivePilot(world, change.Target.Id))
            {
                throw new InvalidDataException("Only an active pilot can own or operate a player channel.");
            }
            if (change.IsEmpty())
            {
                policies.Remove(change.Target);
            }
            else
            {
                policies[change.Target] = change;
            }
        }
        if (hadActiveOwner && !HasActiveOwner(world, channel.OwnerId, policies))
        {
            throw new InvalidDataException("A channel must retain at least one active owner.");
        }
        if (policies.Count > 0)
        {
            saved ??= world.Add(new SavedChatModeration { RoomId = room.Id }).Entity;
            saved.PoliciesJson = JsonSerializer.Serialize(policies.Values);
        }
        else if (saved is not null)
        {
            world.Remove(saved);
        }
        world.Commit();
    }

    internal static void RemoveRoom(WorldAction world, long roomId)
    {
        if (world.Set<SavedChatModeration>().Find(roomId) is { } saved)
        {
            world.Remove(saved);
        }
        if (world.Set<SavedStaffChatMutes>().Find(roomId, (int)ChatRoomKind.Player) is { } staffMutes)
        {
            world.Remove(staffMutes);
        }
    }

    private static ChatRoomModeration[] Policies(SavedChatModeration? saved) =>
        saved is null ? [] : JsonSerializer.Deserialize<ChatRoomModeration[]>(saved.PoliciesJson) ?? [];

    private static StaffChatMute[] StaffMutes(SavedStaffChatMutes? saved) =>
        saved is null ? [] : JsonSerializer.Deserialize<StaffChatMute[]>(saved.MutesJson) ?? [];

    private static bool HasActiveOwner(
        WorldAction world,
        long founder,
        IReadOnlyDictionary<ChatAccessTarget, ChatRoomModeration> policies
    ) =>
        policies.GetValueOrDefault(new(ChatAccessKind.Character, founder))?.FounderAffiliationChanged != true && ActivePilot(world, founder)
        || policies.Values.Any(policy => policy.Affiliation == ChatRoomAffiliation.Owner && ActivePilot(world, policy.Target.Id));

    private static bool ActivePilot(WorldAction world, long id) =>
        world.PilotExists(id) && world.Set<SavedCharacterDeletion>().Find(id)?.DeletedAt is null;
}

internal static class ChatModerationSchema
{
    internal const string Table = "WorldChatModeration";
    internal const string StaffTable = "WorldStaffChatMutes";

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedChatModeration>().ToTable(Table).HasKey(row => row.RoomId);
        model.Entity<SavedStaffChatMutes>().ToTable(StaffTable).HasKey(row => new { row.RoomId, row.Kind });
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldChatModeration(
                RoomId INTEGER PRIMARY KEY REFERENCES WorldPlayerChatRoom(Id) ON DELETE CASCADE,
                PoliciesJson TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldStaffChatMutes(
                RoomId INTEGER NOT NULL,
                Kind INTEGER NOT NULL,
                MutesJson TEXT NOT NULL,
                PRIMARY KEY(RoomId,Kind));
            """
        );
}
