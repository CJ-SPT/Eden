using System.Collections.Immutable;
using Eden.Data.World.Alliances;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Characters;

[Injectable]
internal sealed partial class UniversalSearchStore(WorldDatabase database, IAlliances alliances) : IUniversalSearch
{
    private static readonly CatalogDefinition<ImmutableDictionary<SearchCategory, SearchNameIndex>> s_index = new(
        "search/universe",
        (catalog, _) => Load(catalog),
        Estimate: index => 1024 + index.Values.Sum(entries => entries.EstimatedBytes)
    );

    public IReadOnlyList<SearchGroup> Search(SearchRequest request) =>
        FindGroups(request).Select(group => new SearchGroup(group.Category, group.Entries.Select(entry => entry.Id).ToArray())).ToArray();

    public IReadOnlyList<SearchEntry> SearchEntries(SearchRequest request) =>
        FindGroups(request).SelectMany(group => group.Entries).ToArray();

    private IEnumerable<(SearchCategory Category, IEnumerable<SearchEntry> Entries)> FindGroups(SearchRequest request)
    {
        UniversalSearchRules.Check(request);
        if (request.OnlyAlternateName)
        {
            foreach (var category in request.Categories)
            {
                yield return (category, []);
            }
            yield break;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var index = catalog.Definition(s_index, 0);
        var resident = LiveWorld.Find(database.Path)?.OwnerDirectory.Snapshot;
        CharacterSearchQuery query = new(request.Query, request.Match);
        using WorldDbContext? world = resident is null ? new(database.Path) : null;
        foreach (var category in request.Categories)
        {
            IEnumerable<SearchEntry> entries = index.GetValueOrDefault(category)?.Select(query, request.HideNpc) ?? [];
            if (category == SearchCategory.Character)
            {
                entries = entries.Concat(
                    resident is not null
                        ? resident.CharacterSearch.Value.Select(query)
                        : world!
                            .Pilots.AsNoTracking()
                            .Select(pilot => new SearchEntry(category, pilot.Id, pilot.Name))
                            .AsEnumerable()
                            .Where(entry => query.Matches(new(entry.Name)))
                );
            }
            if (category == SearchCategory.Corporation)
            {
                entries = entries.Concat(
                    resident is not null
                        ? resident.CorporationSearch.Value.Select(query)
                        : world!
                            .Set<SavedCorporation>()
                            .AsNoTracking()
                            .Select(corporation => new SearchEntry(category, corporation.Id, corporation.Name))
                            .AsEnumerable()
                            .Where(entry => query.Matches(new(entry.Name)))
                );
            }
            if (category == SearchCategory.Alliance && resident is not null)
            {
                entries = entries.Concat(
                    alliances
                        .List()
                        .Select(alliance => new SearchEntry(category, alliance.Id, alliance.Details.Name))
                        .Where(entry => query.Matches(new(entry.Name)))
                );
            }
            yield return (
                category,
                entries
                    .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(entry => entry.Id)
                    .DistinctBy(entry => entry.Id)
                    .Take(CharacterSearchRules.MaximumResults)
            );
        }
    }

    public IReadOnlyList<SearchEntry> Owners(IReadOnlyList<long> ids)
    {
        if (ids.Count == 0)
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var index = catalog.Definition(s_index, 0);
        return new[] { SearchCategory.Corporation, SearchCategory.Faction }
            .SelectMany(category => ids.Distinct().Select(id => index.GetValueOrDefault(category)?.Find(id)))
            .OfType<SearchEntry>()
            .Concat(
                LiveWorld.Find(database.Path) is null
                    ? []
                    : ids.Distinct()
                        .Where(id => id is >= AllianceRules.FirstAllianceId and <= int.MaxValue)
                        .Select(id => alliances.Read((int)id))
                        .OfType<Alliance>()
                        .Select(alliance => new SearchEntry(SearchCategory.Alliance, alliance.Id, alliance.Details.Name))
            )
            .OrderBy(entry => entry.Id)
            .ToArray();
    }

    public IReadOnlyList<SearchEntry> PlayerOrganizations(CharacterSearchQuery query)
    {
        if (LiveWorld.Find(database.Path) is not { } resident)
        {
            return [];
        }
        return resident.Economy.Inspect(world =>
            (IReadOnlyList<SearchEntry>)
                resident
                    .OwnerDirectory.Snapshot.CorporationSearch.Value.Select(query)
                    .Where(entry => world.Set<SavedCorporation>().Find((int)entry.Id) is { ClosedAt: null })
                    .Concat(
                        world
                            .Filter<SavedAlliance>(row => row.ClosedAt == null)
                            .Where(row => query.Matches(new(row.Name)))
                            .Select(row => new SearchEntry(SearchCategory.Alliance, row.Id, row.Name))
                    )
                    .ToArray()
        );
    }

    private static ImmutableDictionary<SearchCategory, SearchNameIndex> Load(CatalogDbContext catalog)
    {
        var definitions = catalog.Definitions;
        List<SearchEntry> entries = [];
        entries.AddRange(definitions.Systems.Values.Select(system => new SearchEntry(SearchCategory.SolarSystem, system.Id, system.Name)));
        entries.AddRange(
            definitions.Constellations.Values.Select(value => new SearchEntry(SearchCategory.Constellation, value.Id, value.Name))
        );
        entries.AddRange(definitions.Regions.Select(region => new SearchEntry(SearchCategory.Region, region.Key, region.Value)));
        entries.AddRange(definitions.StationNames.Select(station => new SearchEntry(SearchCategory.Station, station.Key, station.Value)));
        entries.AddRange(
            definitions.NpcCorporations.Select(corporation => new SearchEntry(
                SearchCategory.Corporation,
                corporation.Key,
                corporation.Value,
                true
            ))
        );
        var published = catalog
            .Records(CatalogData.Client.Types)
            .Where(type => type.Value.Published == 1)
            .Select(type => type.Key)
            .ToHashSet();
        entries.AddRange(
            definitions
                .Items.Values.Where(type => published.Contains(type.Id))
                .Select(type => new SearchEntry(SearchCategory.ItemType, type.Id, type.Name))
        );

        var npcs = catalog.Records(CatalogData.Client.Npccharacters).Where(npc => npc.Value.Deleted != 1).ToArray();
        var factions = catalog.Records(CatalogData.Client.Factions);
        var nameIds = npcs.Select(npc => npc.Value.NameID).Concat(factions.Values.Select(faction => faction.NameID)).OfType<long>();
        var names = catalog.ReadMany(CatalogData.Client.LocalizationFsdEnUs, nameIds);
        var npcFallback = catalog.Records(CatalogData.Sde.NpcCharacters);
        foreach (var (id, npc) in npcs)
        {
            string? name = names.GetValueOrDefault(npc.NameID ?? 0)?.Text;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = npcFallback.GetValueOrDefault(id)?.Name?.En;
            }
            if (!string.IsNullOrWhiteSpace(name))
            {
                entries.Add(new(SearchCategory.Character, id, name, true));
                if (npc.Agent is { AgentType: > (long)AgentType.NonAgent })
                {
                    entries.Add(new(SearchCategory.Agent, id, name, true));
                }
            }
        }
        var factionFallback = catalog.Records(CatalogData.Sde.Factions);
        foreach (var (id, faction) in factions)
        {
            string? name = names.GetValueOrDefault(faction.NameID ?? 0)?.Text;
            if (string.IsNullOrWhiteSpace(name))
            {
                name = factionFallback.GetValueOrDefault(id)?.Name?.En;
            }
            if (!string.IsNullOrWhiteSpace(name))
            {
                entries.Add(new(SearchCategory.Faction, id, name, true));
            }
        }
        return entries.GroupBy(entry => entry.Category).ToImmutableDictionary(group => group.Key, group => new SearchNameIndex(group));
    }
}
