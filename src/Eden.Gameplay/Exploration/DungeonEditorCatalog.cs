using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Exploration;

public sealed record DungeonEditorSite(int Id, int? NameId, int? FactionId, int? ArchetypeId);

public sealed record DungeonEditorLabel(int Id, string Name);

public sealed record DungeonEditorPaletteGroup(int Id, string Name, IReadOnlyList<DungeonEditorLabel> Types);

public sealed record DungeonEditorRoom(int Id, string Name, SpacePosition Origin);

public interface IDungeonEditorCatalog
{
    IReadOnlyList<DungeonEditorSite> Sites(int? dungeonId, int? factionId, int? archetypeId);
    IReadOnlyList<DungeonEditorLabel> Archetypes();
    IReadOnlyList<int> Factions();
    IReadOnlyList<DungeonEditorLabel> Rooms(int dungeonId);
    IReadOnlyList<DungeonEditorRoom> PreviewRooms(int dungeonId);
    IReadOnlyList<DungeonEditorPaletteGroup> Palette();
}
