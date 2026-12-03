using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class VoidSpaceSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedVoidSpaceRun>();
        row.ToTable("WorldVoidSpaceRun").HasKey(run => run.PilotId);
        row.Property(run => run.State).HasConversion(state => Serialize(state), state => Deserialize(state));
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw("CREATE TABLE IF NOT EXISTS WorldVoidSpaceRun(PilotId INTEGER PRIMARY KEY, State TEXT NOT NULL)");

    internal static string Serialize(VoidSpaceRun run) => JsonSerializer.Serialize(run, WireFormat);

    internal static VoidSpaceRun Deserialize(string state) =>
        JsonSerializer.Deserialize<VoidSpaceRun>(state, WireFormat) ?? throw new InvalidDataException("A saved Void Space run is invalid.");

    private static readonly JsonSerializerOptions WireFormat = new() { IgnoreReadOnlyProperties = true };
}
