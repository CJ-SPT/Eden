using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Catalog;

public sealed partial class CatalogDbContext
{
    private static readonly CatalogDefinition<ImmutableArray<DungeonEditorSite>> s_sites = new(
        "dungeon/editor-sites",
        (catalog, _) =>
            catalog
                .Database.SqlQuery<DungeonEditorSite>(
                    $"""
                    SELECT CAST(Key AS INTEGER) AS Id,
                        NULLIF(json_extract(Data,'$.dungeonNameID'),0) AS NameId,
                        NULLIF(json_extract(Data,'$.factionID'),0) AS FactionId,
                        NULLIF(json_extract(Data,'$.archetypeID'),0) AS ArchetypeId
                    FROM SourceRecord WHERE Dataset={CatalogData.Client.Dungeons.Name}
                    ORDER BY Id
                    """
                )
                .ToImmutableArray(),
        Estimate: sites => sites.Length * 64L
    );

    // These categories describe items that can exist as scenery, celestial objects, NPCs, or pilot-controlled objects.
    // EVE.js 261130.2 dungeonEditorAuthority.getPalette uses the same selection.
    private static readonly int[] s_paletteCategories =
    [
        (int)InventoryCategory.Celestial,
        (int)InventoryCategory.Station,
        (int)InventoryCategory.Ship,
        (int)InventoryCategory.Entity,
        (int)InventoryCategory.Drone,
        (int)InventoryCategory.Deployable,
        (int)InventoryCategory.Starbase,
        (int)InventoryCategory.Asteroid,
        (int)InventoryCategory.SovereigntyStructure,
        (int)InventoryCategory.Orbitals,
        (int)InventoryCategory.Structure,
        (int)InventoryCategory.Fighter,
    ];

    private static readonly CatalogDefinition<ImmutableArray<DungeonEditorPaletteGroup>> s_palette = new(
        "dungeon/editor-palette",
        (catalog, _) =>
            catalog
                .Set<ItemType>()
                .Where(type => type.Name != "" && s_paletteCategories.Contains(type.Group.CategoryId))
                .OrderBy(type => type.Id)
                .Select(type => new
                {
                    type.Id,
                    type.Name,
                    type.GroupId,
                    GroupName = type.Group.Name,
                })
                .AsEnumerable()
                .GroupBy(type => (type.GroupId, type.GroupName))
                .OrderBy(group => group.Key.GroupId)
                .Select(group => new DungeonEditorPaletteGroup(
                    group.Key.GroupId,
                    group.Key.GroupName,
                    group.Select(type => new DungeonEditorLabel(type.Id, type.Name)).ToImmutableArray()
                ))
                .ToImmutableArray(),
        Estimate: groups => groups.Sum(group => 128L + group.Types.Sum(type => 64L + type.Name.Length * 2L))
    );

    internal ImmutableArray<DungeonEditorSite> DungeonEditorSites() => GlobalDefinition(s_sites);

    internal ImmutableArray<DungeonEditorPaletteGroup> DungeonEditorPalette() => GlobalDefinition(s_palette);
}
