using System.Collections.Immutable;
using Eden.Gameplay.Maps;
using Eden.Infrastructure.Registration;
using Eden.World.Agents;
using Eden.World.Catalog;
using Eden.World.Storage;

namespace Eden.World.Maps;

[Injectable]
internal sealed class MapAgentSiteStore(WorldDatabase database) : IMapAgentSites
{
    private enum Locale
    {
        English,
        German,
        Spanish,
        French,
        Italian,
        Japanese,
        Korean,
        Russian,
        Chinese,
    }

    private static readonly CatalogDefinition<ImmutableArray<MapAgentSite>> s_sites = new(
        "map/public-agent-sites",
        (catalog, language) => Load(catalog, (Locale)language),
        Estimate: sites => 256 + sites.Length * 256L
    );

    public IReadOnlyList<MapAgentSite> Sites(string languageId)
    {
        // Build 3662168 localization/internalUtil.py normalizes short language IDs and defaults to English.
        var locale = languageId.ToLowerInvariant() switch
        {
            "de" => Locale.German,
            "es" => Locale.Spanish,
            "fr" => Locale.French,
            "it" => Locale.Italian,
            "ja" => Locale.Japanese,
            "ko" => Locale.Korean,
            "ru" => Locale.Russian,
            "zh" => Locale.Chinese,
            _ => Locale.English,
        };
        using CatalogDbContext catalog = new(database.CatalogPath);
        return catalog.Definition(s_sites, (int)locale);
    }

    private static ImmutableArray<MapAgentSite> Load(CatalogDbContext catalog, Locale locale)
    {
        var sites = AgentSpaceCatalog
            .Sites(catalog)
            .DistinctBy(site => (site.Location.SystemId, site.DungeonId))
            .OrderBy(site => site.Location.SystemId)
            .ThenBy(site => site.DungeonId)
            .ToArray();
        var names = Names(catalog, locale, sites.Select(site => site.DungeonNameId));
        return sites
            .Select(site => new MapAgentSite(
                site.Location.SystemId,
                site.DungeonId,
                site.Difficulty,
                names.GetValueOrDefault(site.DungeonNameId) ?? site.Beacon.Name!
            ))
            .ToImmutableArray();
    }

    private static IReadOnlyDictionary<long, string?> Names(CatalogDbContext catalog, Locale locale, IEnumerable<long> ids)
    {
        var source = locale switch
        {
            Locale.German => CatalogData.Client.LocalizationFsdDe,
            Locale.Spanish => CatalogData.Client.LocalizationFsdEs,
            Locale.Japanese => CatalogData.Client.LocalizationFsdJa,
            Locale.Korean => CatalogData.Client.LocalizationFsdKo,
            Locale.Russian => CatalogData.Client.LocalizationFsdRu,
            Locale.Chinese => CatalogData.Client.LocalizationFsdZh,
            _ => null,
        };
        if (source is not null)
        {
            return catalog.ReadMany(source, ids).ToDictionary(row => row.Key, row => row.Value.Text);
        }
        return locale switch
        {
            Locale.French => catalog
                .ReadMany(CatalogData.Client.LocalizationFsdFr, ids)
                .ToDictionary(row => row.Key, row => row.Value.Text),
            Locale.Italian => catalog
                .ReadMany(CatalogData.Client.LocalizationFsdIt, ids)
                .ToDictionary(row => row.Key, row => row.Value.Text),
            _ => ImmutableDictionary<long, string?>.Empty,
        };
    }
}
