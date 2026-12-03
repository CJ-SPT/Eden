using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

internal static class HostedOperationSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedHostedOperations>();
        row.ToTable("WorldHostedOperations").HasKey(operation => operation.PilotId);
        row.Property(operation => operation.State)
            .HasConversion(
                state => JsonSerializer.Serialize(state, (JsonSerializerOptions?)null),
                state => JsonSerializer.Deserialize<HostedOperationState>(state, (JsonSerializerOptions?)null)!
            );
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldHostedOperations(PilotId INTEGER PRIMARY KEY, State TEXT NOT NULL);
            """
        );
}
