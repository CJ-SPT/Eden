using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static class EssReserveSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedEssReserve>();
        row.ToTable("WorldEssReserve").HasKey(bank => bank.SystemId);
        row.Property(bank => bank.Thefts)
            .HasConversion(
                data => JsonSerializer.Serialize(data, (JsonSerializerOptions?)null),
                data => JsonSerializer.Deserialize<ImmutableArray<EssTheft>>(data, (JsonSerializerOptions?)null)
            );
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldEssReserve(
                SystemId INTEGER PRIMARY KEY, Cents INTEGER NOT NULL CHECK(Cents >= 0),
                Total INTEGER NOT NULL, Remaining INTEGER NOT NULL, LastPulseAt INTEGER NOT NULL, NextPulseAt INTEGER,
                Thefts TEXT NOT NULL);
            """
        );
}
