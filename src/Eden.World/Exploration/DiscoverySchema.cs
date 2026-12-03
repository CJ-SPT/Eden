using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class DiscoverySchema
{
    internal static void Configure(ModelBuilder model)
    {
        var progress = model.Entity<SavedDiscoveryProgress>().ToTable("WorldDiscoveryProgress");
        progress.HasKey(row => row.PilotId);
        progress.HasOne<Pilot>().WithMany().HasForeignKey(row => row.PilotId);
        progress.Property(row => row.PilotId).ValueGeneratedNever();
        progress.Property(row => row.State).HasColumnName("Payload").HasConversion(state => Serialize(state), value => Deserialize(value));
    }

    internal static string Serialize(DiscoveryState state) => JsonSerializer.Serialize(state);

    internal static DiscoveryState Deserialize(string value) =>
        JsonSerializer.Deserialize<DiscoveryState>(value) ?? throw new InvalidDataException("Missing saved Discovery progress.");

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldDiscoveryProgress(
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE, Payload TEXT NOT NULL);
            """
        );
}
