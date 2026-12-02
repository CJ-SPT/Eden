using System.Collections.Frozen;
using Eden.Data.World.Mining;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Mining;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;

namespace Eden.World.Exploration;

internal sealed record AgencyOreView(AgencyOreDirectory Directory, long Deadline);

internal sealed partial class AgencyDirectory
{
    // The build 3662168 tracker uses a zero-argument request. EVE.js supplies the five-jump range from the session.
    private const int OreMapRange = 5;
    private static readonly AgencyOreDirectory s_emptyOre = new([], []);
    private static readonly CatalogDefinition<FrozenSet<int>> s_ordinaryOreSystems = new(
        "agency-ordinary-ore-systems",
        (catalog, _) =>
            catalog
                .FirstCelestialPositions()
                .Keys.Where(system => MiningSiteCatalog.Eligible(catalog, system, 0, MiningFamily.Ore).Any())
                .ToFrozenSet()
    );

    public AgencyOreDirectory Ore(long now)
    {
        var live = LiveWorld.Find(database.Path);
        if (live is null)
        {
            return s_emptyOre;
        }
        using var ownership = live.EnterShared(nameof(Ore));
        return (live.Reads?.AgencyOre(database.Catalog.Identity.Generation, now, () => ReadOre(live, now)) ?? ReadOre(live, now)).Directory;
    }

    public IReadOnlyList<AgencySystemCount> OreInRange(int systemId, long now)
    {
        var available = Ore(now).Available;
        if (available.Count == 0)
        {
            return available;
        }
        var catalog = database.Catalog;
        return available.Where(count => catalog.StargateDistance(systemId, count.SystemId) is <= OreMapRange).ToArray();
    }

    private AgencyOreView ReadOre(LiveWorld live, long now) =>
        live.Economy.Inspect(world =>
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            var online = world
                .Filter<SavedSovereigntyUpgrade>(row => row.PowerState == SovereigntyUpgradePower.Online)
                .Select(row => new { row.SystemId, row.TypeId })
                .AsEnumerable()
                .Select(row => (row.SystemId, row.TypeId))
                .ToHashSet();
            var oreGenerations = world.Filter<SavedMiningSite>(site => site.Family == MiningFamily.Ore).AsEnumerable().ToArray();
            var generations = oreGenerations
                .Where(site => MiningSiteCatalog.Find(site.DungeonId) is null)
                .GroupBy(site => (site.SystemId, TypeId: site.DungeonId))
                .ToDictionary(group => group.Key, group => group.MaxBy(site => site.Id)!);

            List<CombatAnomaly> known = [];
            List<int> available = [];
            long deadline = long.MaxValue;
            foreach (var slot in generations.Keys.Union(online).Order())
            {
                if (SovereigntySites.Ore(catalog, slot.TypeId) is not { } profile)
                {
                    continue;
                }
                var site = generations.GetValueOrDefault(slot);
                if (site is { ReplaceAt: null } && site.ExpiresAt > now)
                {
                    known.Add(MiningSiteStore.SovereigntyContact(site, profile));
                    available.Add(slot.SystemId);
                    deadline = Math.Min(deadline, site.ExpiresAt);
                }
                else if (online.Contains(slot) && catalog.CelestialsInSystem(slot.SystemId).Any())
                {
                    long? replacement =
                        site?.ReplaceAt ?? (site is null ? null : checked(site.ExpiresAt + MiningSiteRules.ReplacementDelay));
                    if (replacement > now)
                    {
                        deadline = Math.Min(deadline, replacement.Value);
                    }
                    else
                    {
                        available.Add(slot.SystemId);
                    }
                }
            }

            var ordinary = oreGenerations
                .Where(site => MiningSiteCatalog.Find(site.DungeonId) is { Family: MiningFamily.Ore })
                .GroupBy(site => site.SystemId)
                .ToDictionary(group => group.Key, group => group.MaxBy(site => site.Id)!);
            var ordinarySystems = catalog.GlobalDefinition(s_ordinaryOreSystems);
            foreach (int system in ordinarySystems.Union(ordinary.Keys))
            {
                var site = ordinary.GetValueOrDefault(system);
                if (site is { ReplaceAt: null } && site.ExpiresAt > now && MiningSiteCatalog.Find(site.DungeonId) is { } profile)
                {
                    known.Add(
                        new(
                            site.Id,
                            ScannerTargetIds.FromMiningSequence(site.Id - MiningSiteRules.FirstSiteId),
                            system,
                            site.DungeonId,
                            profile.NameId,
                            profile.Difficulty,
                            new(site.X, site.Y, site.Z),
                            true,
                            [],
                            FactionId: 0,
                            Mining: MiningFamily.Ore
                        )
                    );
                    deadline = Math.Min(deadline, site.ExpiresAt);
                    available.Add(system);
                }
                else if (ordinarySystems.Contains(system))
                {
                    long? due = site?.ReplaceAt ?? (site is null ? null : checked(site.ExpiresAt + MiningSiteRules.ReplacementDelay));
                    if (due > now)
                    {
                        deadline = Math.Min(deadline, due.Value);
                    }
                    else
                    {
                        available.Add(system);
                    }
                }
            }

            foreach (var reserve in BulwarkSlots(catalog, world))
            {
                if (reserve.Site is { ReplaceAt: null } site && site.ExpiresAt > now)
                {
                    known.Add(MiningSiteStore.BulwarkContact(site, reserve.Profile));
                    available.Add(site.SystemId);
                    deadline = Math.Min(deadline, site.ExpiresAt);
                }
            }

            return new AgencyOreView(
                new(
                    known
                        .GroupBy(site => site.SystemId)
                        .OrderBy(g => g.Key)
                        .Select(group => new AnomalySystemSites(group.Key, group.ToArray()))
                        .ToArray(),
                    available
                        .GroupBy(id => id)
                        .OrderBy(g => g.Key)
                        .Select(group => new AgencySystemCount(group.Key, group.Count()))
                        .ToArray()
                ),
                deadline
            );
        });
}
