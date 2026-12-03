using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class DungeonPlaytestSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedDungeonPlaytest>();
        row.ToTable("WorldDungeonPlaytest").HasKey(value => value.Slot);
        row.Property(value => value.Run).HasConversion(run => Serialize(run), saved => Deserialize(saved));
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS WorldDungeonPlaytest(Slot INTEGER PRIMARY KEY, Run TEXT NOT NULL)");

    internal static string Serialize(DungeonPlaytestRun run) => JsonSerializer.Serialize(run, s_wireFormat);

    internal static DungeonPlaytestRun Deserialize(string run) =>
        JsonSerializer.Deserialize<DungeonPlaytestRun>(run, s_wireFormat)
        ?? throw new InvalidDataException("A saved dungeon playtest is invalid.");

    private static readonly JsonSerializerOptions s_wireFormat = new() { IgnoreReadOnlyProperties = true };
}
