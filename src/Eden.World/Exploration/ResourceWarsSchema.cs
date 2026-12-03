using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class ResourceWarsSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedResourceWarsExpedition>();
        row.ToTable("WorldResourceWarsExpedition").HasKey(expedition => expedition.SystemId);
        row.Property(expedition => expedition.Run)
            .HasConversion(
                state => JsonSerializer.Serialize(state, (JsonSerializerOptions?)null),
                state => JsonSerializer.Deserialize<ResourceWarsRun>(state, (JsonSerializerOptions?)null)!
            );
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldResourceWarsExpedition(SystemId INTEGER PRIMARY KEY, Run TEXT NOT NULL);
            """
        );
}
