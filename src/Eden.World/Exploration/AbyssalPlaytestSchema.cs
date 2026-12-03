using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class AbyssalPlaytestSchema
{
    private static readonly JsonSerializerOptions s_format = new() { IgnoreReadOnlyProperties = true };

    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedAbyssalPlaytest>();
        row.ToTable("WorldAbyssalPlaytest").HasKey(value => value.Slot);
        row.Property(value => value.State).HasConversion(state => Serialize(state), saved => Deserialize(saved));
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS WorldAbyssalPlaytest(Slot INTEGER PRIMARY KEY, State TEXT NOT NULL)");

    internal static string Serialize(AbyssalPlaytestState state) => JsonSerializer.Serialize(state, s_format);

    internal static AbyssalPlaytestState Deserialize(string state) =>
        JsonSerializer.Deserialize<AbyssalPlaytestState>(state, s_format)
        ?? throw new InvalidDataException("The saved Abyssal playtest is invalid.");
}
