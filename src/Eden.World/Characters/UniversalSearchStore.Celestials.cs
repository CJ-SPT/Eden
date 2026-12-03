using System.Collections.Immutable;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.World.Catalog;

namespace Eden.World.Characters;

internal sealed partial class UniversalSearchStore
{
    // Build 3662168 EveConfig._GetCelestialNameDataFromLocalRow uses these inventory groups.
    private enum NamedCelestialGroup
    {
        Sun = 6,
        Planet = 7,
        Moon = 8,
        AsteroidBelt = 9,
        Stargate = 10,
    }

    private static readonly string[] s_romanUnits = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX"];

    // The largest group contains 344,457 moons. Keep one compact ordered name array for each group in use.
    private static readonly CatalogDefinition<ImmutableArray<KnownLocationSearchResult>> s_knownLocations = new(
        "search/known-celestials",
        LoadKnownLocations,
        Estimate: rows => 1024 + rows.Sum(row => 112L + 2L * row.Name.Length)
    );

    public IReadOnlyList<KnownLocationSearchResult> KnownLocations(int groupId, CharacterSearchQuery query)
    {
        if (!Enum.IsDefined((NamedCelestialGroup)groupId))
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        string term = query.Name.Words[0];
        return catalog
            .Definition(s_knownLocations, groupId)
            .Where(row => row.Name.Contains(term, StringComparison.OrdinalIgnoreCase) && query.Matches(new(row.Name)))
            .Take(CharacterSearchRules.MaximumResults)
            .ToArray();
    }

    private static ImmutableArray<KnownLocationSearchResult> LoadKnownLocations(CatalogDbContext catalog, int groupId)
    {
        var definitions = catalog.Definitions;
        var systems = definitions.Systems;
        var types = definitions.Items;
        List<KnownLocationSearchResult> rows = [];
        foreach (var body in catalog.CelestialSearchRows(groupId))
        {
            if (!systems.TryGetValue(body.SystemId, out var system))
            {
                continue;
            }
            string? name = Name((NamedCelestialGroup)groupId, body, system.Name, systems, types);
            if (name is not null)
            {
                rows.Add(new(body.Id, name, body.TypeId, groupId, system.Id, system.ConstellationId, system.RegionId));
            }
        }
        return rows.OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.Id).ToImmutableArray();
    }

    private static string? Name(
        NamedCelestialGroup group,
        CatalogCelestialSearchRow body,
        string system,
        IReadOnlyDictionary<int, CatalogSystemDefinition> systems,
        IReadOnlyDictionary<int, CatalogItemDefinition> types
    )
    {
        if (group == NamedCelestialGroup.Stargate)
        {
            // The stargate name ID stores the destination system ID rather than a localization message ID.
            return body.NameId is int destination ? systems.GetValueOrDefault(destination)?.Name : null;
        }
        if (!string.IsNullOrWhiteSpace(body.LocalizedName))
        {
            return body.LocalizedName;
        }
        if (group == NamedCelestialGroup.Sun)
        {
            return $"{system} - Star";
        }
        // The pinned catalog has at most eighteen numbered planet orbits per system.
        if (body.CelestialIndex is not int index || index is < 1 or > 18)
        {
            return null;
        }
        string planet = $"{system} {new string('X', index / 10)}{s_romanUnits[index % 10]}";
        return (group, body.OrbitIndex) switch
        {
            (NamedCelestialGroup.Planet, _) => planet,
            (NamedCelestialGroup.Moon, int orbit) => string.Create(CultureInfo.InvariantCulture, $"{planet} - Moon {orbit}"),
            (NamedCelestialGroup.AsteroidBelt, int orbit) when types.TryGetValue(body.TypeId, out var type) => string.Create(
                CultureInfo.InvariantCulture,
                $"{planet} - {type.Name} {orbit}"
            ),
            _ => null,
        };
    }
}
