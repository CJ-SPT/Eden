using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat.Npcs;

internal static class NpcBountyJournalSchema
{
    internal const int Version = 246;

    internal static void Configure(ModelBuilder model) =>
        model
            .Entity<NpcBounty>()
            .Property(row => row.Breakdown)
            .HasConversion(value => WriteBreakdown(value), json => json == null ? null : ReadBreakdown(json));

    internal static void Upgrade(WorldDbContext world)
    {
        if (!world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldNpcBounty')").Contains("Breakdown"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldNpcBounty ADD COLUMN Breakdown TEXT");
        }
    }

    internal static bool ValidBreakdown(SavedNpcBountyBreakdown? breakdown) =>
        breakdown is null || breakdown.Counts is { Count: > 0 } counts && counts.All(pair => pair.Key > 0 && pair.Value > 0);

    internal static SavedNpcBountyBreakdown ReadBreakdown(string json) =>
        JsonSerializer.Deserialize<SavedNpcBountyBreakdown>(json) is { } breakdown && ValidBreakdown(breakdown)
            ? breakdown
            : throw new InvalidDataException("Invalid saved NPC bounty breakdown.");

    private static string? WriteBreakdown(SavedNpcBountyBreakdown? breakdown) =>
        breakdown is null ? null : JsonSerializer.Serialize(breakdown);
}
