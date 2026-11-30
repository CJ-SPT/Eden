namespace Eden.Gameplay.Maps;

public sealed record MapAgentSite(int SystemId, int DungeonId, int? Difficulty, string Name);

public interface IMapAgentSites
{
    IReadOnlyList<MapAgentSite> Sites(string languageId);
}
