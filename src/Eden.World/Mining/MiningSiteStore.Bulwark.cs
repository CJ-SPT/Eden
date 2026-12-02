using Eden.Data.World.Mining;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Mining;

internal sealed partial class MiningSiteStore
{
    // Keep the reserve warp grid separate from ordinary mining and combat sites.
    private const int BulwarkPlacement = 28;

    private IReadOnlyList<CombatAnomaly> BulwarkAnomalies(int system, long now)
    {
        var catalog = database.Catalog;
        if (
            BulwarkMiningCatalog.Profiles(catalog).GetValueOrDefault(system) is not { } profile
            || LiveWorld.Find(database.Path) is not { } live
        )
        {
            return [];
        }
        using var ownership = live.Enter();
        return (live.Reads?.MiningSites(system, MiningFamily.Bulwark, catalog.Identity.Generation, now, Read) ?? Read()).Sites;

        MiningSiteView Read()
        {
            using var world = live.Economy.Begin(new(systems: [system]));
            var latest = world
                .Filter<SavedMiningSite>(s => s.SystemId == system && s.Family == MiningFamily.Bulwark)
                .Select(s => (long?)s.Id)
                .Max();
            var site = latest is long previousId ? world.Set<SavedMiningSite>().Find(previousId) : null;
            if (site is { ReplaceAt: null } && site.ExpiresAt <= now)
            {
                Retire(world, site, site.ExpiresAt);
            }
            if (site is null || site.ReplaceAt <= now)
            {
                var definition = site?.DungeonId == profile.Regular.DungeonId ? profile.Small : profile.Regular;
                var anchor = catalog.CelestialsInSystem(system).MinBy(c => c.Id)!;
                double offset = CombatAnomalyRules.PlacementOffset * BulwarkPlacement;
                site = new()
                {
                    Id = Math.Max(MiningSiteRules.FirstSiteId, (world.Set<SavedMiningSite>().Select(s => (long?)s.Id).Max() ?? 0) + 1),
                    SystemId = system,
                    Family = MiningFamily.Bulwark,
                    DungeonId = definition.DungeonId,
                    X = anchor.X - offset,
                    Y = anchor.Y + offset,
                    Z = anchor.Z + offset,
                    ExpiresAt = checked(now + MiningSiteRules.Lifetime),
                };
                world.Add(site);
                CreateDeposits(world, site, definition);
            }
            var view = site.ReplaceAt is long due
                ? new MiningSiteView(due, [])
                : new MiningSiteView(site.ExpiresAt, [BulwarkContact(site, profile)]);
            world.Commit();
            return view;
        }
    }

    internal static CombatAnomaly BulwarkContact(SavedMiningSite site, BulwarkMiningProfile profile)
    {
        var definition = site.DungeonId == profile.Small.DungeonId ? profile.Small : profile.Regular;
        return new(
            site.Id,
            ScannerTargetIds.FromMiningSequence(site.Id - MiningSiteRules.FirstSiteId),
            site.SystemId,
            definition.DungeonId,
            definition.NameId,
            definition.Difficulty,
            new(site.X, site.Y, site.Z),
            true,
            [],
            FactionId: profile.FactionId,
            Mining: MiningFamily.Ore
        );
    }
}
