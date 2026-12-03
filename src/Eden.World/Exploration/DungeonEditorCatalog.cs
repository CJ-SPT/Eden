using System.Collections.Immutable;
using System.Globalization;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Storage;

namespace Eden.World.Exploration;

[Injectable]
internal sealed class DungeonEditorCatalog(WorldDatabase database) : IDungeonEditorCatalog
{
    public IReadOnlyList<DungeonEditorSite> Sites(int? dungeonId, int? factionId, int? archetypeId) =>
        ReadSites()
            .Where(site =>
                (dungeonId is null || site.Id == dungeonId)
                && (factionId is null || site.FactionId == factionId)
                && (archetypeId is null || site.ArchetypeId == archetypeId)
            )
            .ToArray();

    public IReadOnlyList<DungeonEditorLabel> Archetypes() =>
        ReadSites()
            .Select(site => site.ArchetypeId)
            .OfType<int>()
            .Distinct()
            .Order()
            .Select(id => new DungeonEditorLabel(id, ArchetypeName(id)))
            .ToArray();

    public IReadOnlyList<int> Factions() => ReadSites().Select(site => site.FactionId).OfType<int>().Distinct().Order().ToArray();

    public IReadOnlyList<DungeonEditorLabel> Rooms(int dungeonId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var rooms = catalog.Read(CatalogData.Client.Dungeons, (long)dungeonId)?.Rooms;
        if (rooms is null)
        {
            return [];
        }
        return rooms
            .Select(room =>
            {
                int id = int.Parse(room.Key, NumberStyles.None, CultureInfo.InvariantCulture);
                string? name = room.Value.RoomName?.TrimStart('\uFEFF').Trim();
                return new DungeonEditorLabel(id, string.IsNullOrEmpty(name) ? $"Room {id}" : name);
            })
            .OrderBy(room => room.Id)
            .ToArray();
    }

    public IReadOnlyList<DungeonEditorPaletteGroup> Palette()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return catalog.DungeonEditorPalette();
    }

    private ImmutableArray<DungeonEditorSite> ReadSites()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return catalog.DungeonEditorSites();
    }

    // Archetype IDs named by build 3662168 appConst.py. The catalog also contains unnamed archetype IDs.
    private static string ArchetypeName(int id) =>
        id switch
        {
            1 => "COSMOS flags",
            2 => "Landmarks",
            3 => "Military depots",
            4 => "Military installations",
            6 => "Military outposts",
            8 => "Naval shipyards",
            14 => "Prison facilities",
            16 => "Sin City",
            19 => "Test sites",
            20 => "Agent missions",
            21 => "Agent offers",
            22 => "Agents in space",
            24 => "Combat sites",
            26 => "Static agent dungeons",
            27 => "Ore anomalies",
            28 => "Ice belts",
            29 => "Combat hacking",
            30 => "Gas clouds",
            31 => "Escalations",
            33 => "Novice faction warfare complexes",
            34 => "Small faction warfare complexes",
            35 => "Medium faction warfare complexes",
            36 => "Large faction warfare complexes",
            37 => "Combat simulators",
            38 => "Wormholes",
            39 => "Ghost sites",
            43 => "Event sites",
            44 => "Relic sites",
            45 => "Data sites",
            46 => "Incursions",
            47 => "Resource Wars",
            48 => "Inception sites",
            49 => "Drifter sites",
            50 => "Sites of interest",
            51 => "Abyssal sites",
            _ => $"Archetype {id}",
        };
}
