using System.Collections.Immutable;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.Catalog.Agents;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;

namespace Eden.World.Agents;

internal sealed record MissionFactionRelationship(int FactionId, double Standing, double SizeRatio);

[Injectable(InjectionType.Singleton)]
internal sealed class MissionFactionStandingCatalog : INpcStandingRelationships
{
    private static readonly Lazy<ImmutableArray<NpcStandingRelationship>> s_rows = new(ReadRelationships);
    private static readonly Lazy<ILookup<int, NpcStandingRelationship>> s_relations = new(() =>
        s_rows.Value.Where(row => row.Value != 0).ToLookup(row => row.TargetId)
    );
    private static readonly CatalogDefinition<ImmutableArray<MissionFactionRelationship>> s_relationships = new(
        "agent-storyline-faction-standings",
        Load,
        Estimate: rows => 128L + rows.Length * 40L
    );

    internal static ImmutableArray<MissionFactionRelationship> ForFaction(CatalogDbContext catalog, int faction) =>
        catalog.Definition(s_relationships, faction);

    public IReadOnlyList<NpcStandingRelationship> Read() => s_rows.Value;

    private static ImmutableArray<MissionFactionRelationship> Load(CatalogDbContext catalog, int faction)
    {
        double? sourceSize = catalog.Read(CatalogData.Client.Factions, (long)faction)?.SizeFactor;
        if (sourceSize is not > 0)
        {
            return [];
        }
        var relationships = s_relations.Value[faction];
        var factions = catalog.ReadMany(CatalogData.Client.Factions, relationships.Select(row => (long)row.SourceId));
        return relationships
            .Where(row => factions.GetValueOrDefault(row.SourceId)?.SizeFactor is > 0)
            .Select(row => new MissionFactionRelationship(
                row.SourceId,
                row.Value,
                sourceSize.Value / factions[row.SourceId].SizeFactor!.Value
            ))
            .ToImmutableArray();
    }

    private static ImmutableArray<NpcStandingRelationship> ReadRelationships()
    {
        // Factual Tranquility standingMgr.GetNPCNPCStandings cache rows recorded in the EVE.js reference.
        using var stream =
            typeof(NpcFactionStanding).Assembly.GetManifestResourceStream("Eden.Data.NpcFactionStandings.json")
            ?? throw new InvalidDataException("The NPC faction standings snapshot is missing.");
        var rows = JsonSerializer.Deserialize<ImmutableArray<NpcFactionStanding>>(stream, JsonSerializerOptions.Web);
        return rows.Select(row => new NpcStandingRelationship(row.FromId, row.ToId, row.Standing)).ToImmutableArray();
    }
}
