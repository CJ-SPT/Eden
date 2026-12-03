using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat;

internal static class EssBankSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedEssBank>();
        row.ToTable("WorldEssBank").HasKey(bank => bank.SystemId);
        row.Property(bank => bank.Contributors)
            .HasConversion(
                data => JsonSerializer.Serialize(data, (JsonSerializerOptions?)null),
                data => JsonSerializer.Deserialize<ImmutableDictionary<long, long>>(data, (JsonSerializerOptions?)null)!
            );
        row.Property(bank => bank.Thefts)
            .HasConversion(
                data => JsonSerializer.Serialize(data, (JsonSerializerOptions?)null),
                data => JsonSerializer.Deserialize<ImmutableArray<EssTheft>>(data, (JsonSerializerOptions?)null)
            );
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldEssBank(
                SystemId INTEGER PRIMARY KEY, AutopayAt INTEGER, MainCents INTEGER NOT NULL CHECK(MainCents >= 0),
                Contributors TEXT NOT NULL, Thefts TEXT NOT NULL);
            """
        );
}
