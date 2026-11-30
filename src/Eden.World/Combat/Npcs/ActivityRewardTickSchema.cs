using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Combat.Npcs;

internal static class ActivityRewardTickSchema
{
    internal const string Table = "WorldActivityRewardTick";

    internal static void Configure(ModelBuilder model)
    {
        var tick = model.Entity<SavedActivityRewardTick>();
        tick.ToTable(Table, table => table.HasCheckConstraint("CK_ActivityRewardTick_SkillPoints", "SkillPoints >= 0"))
            .HasKey(row => new { row.PilotId, row.DueAt });
        tick.HasOne<Pilot>().WithMany().HasForeignKey(row => row.PilotId).OnDelete(DeleteBehavior.Cascade);
        tick.Property(row => row.Bounties).HasConversion(bounties => WriteBounties(bounties), json => ReadBounties(json));
    }

    internal static ImmutableSortedDictionary<int, SavedActivityBounty> ReadBounties(string json) =>
        JsonSerializer.Deserialize<ImmutableSortedDictionary<int, SavedActivityBounty>>(json)
        ?? throw new InvalidDataException("Missing saved bounty totals.");

    private static string WriteBounties(ImmutableSortedDictionary<int, SavedActivityBounty> bounties) => JsonSerializer.Serialize(bounties);
}
