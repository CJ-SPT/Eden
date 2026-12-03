using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed record AgencyBulwarkView(IReadOnlyList<AgencySystemCount> Counts, long Deadline);

internal sealed partial class AgencyDirectory
{
    public IReadOnlyList<AgencySystemCount> Bulwark(long now)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        using var ownership = live.EnterShared(nameof(Bulwark));
        return (
            live.Reads?.AgencyBulwark(database.Catalog.Identity.Generation, now, () => ReadBulwark(live, now)) ?? ReadBulwark(live, now)
        ).Counts;
    }

    private AgencyBulwarkView ReadBulwark(LiveWorld live, long now) =>
        live.Economy.Inspect(world =>
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            List<AgencySystemCount> counts = [];
            long deadline = long.MaxValue;
            foreach (var (system, _, site) in BulwarkSlots(catalog, world))
            {
                long? replacement =
                    site?.ReplaceAt ?? (site is null ? null : checked(site.ExpiresAt + MiningSiteRules.BulwarkReplacementDelay));
                if (site is { ReplaceAt: null } && site.ExpiresAt > now)
                {
                    deadline = Math.Min(deadline, site.ExpiresAt);
                }
                else if (replacement is long due && due > now)
                {
                    deadline = Math.Min(deadline, due);
                    continue;
                }
                // A configured slot is available before its grid is materialized, like remote ice discovery.
                counts.Add(new(system, 1));
            }
            return new AgencyBulwarkView(counts.ToArray(), deadline);
        });

    private static IEnumerable<(int System, BulwarkMiningProfile Profile, SavedMiningSite? Site)> BulwarkSlots(
        CatalogDbContext catalog,
        WorldAction world
    )
    {
        var profiles = BulwarkMiningCatalog.Profiles(catalog.Definitions);
        if (profiles.Count == 0)
        {
            yield break;
        }
        var latest = world
            .Filter<SavedMiningSite>(site => site.Family == MiningFamily.Bulwark)
            .AsEnumerable()
            .GroupBy(site => site.SystemId)
            .ToDictionary(group => group.Key, group => group.MaxBy(site => site.Id)!);
        foreach (var (system, profile) in profiles.OrderBy(pair => pair.Key))
        {
            yield return (system, profile, latest.GetValueOrDefault(system));
        }
    }
}
