using System.Text.Json;
using Eden.Data.World.Planetary;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyPlanetaryResources(int PlanetId, string StateJson);

    private void RegisterPlanetaryResources() =>
        Register(
            new EconomyTable<SavedPlanetaryResources, EconomyPlanetaryResources>(
                "WorldPlanetaryResources",
                row => new(row.PlanetId),
                row => new(row.PlanetId, row.StateJson),
                state => new SavedPlanetaryResources { PlanetId = state.PlanetId, StateJson = state.StateJson },
                ProjectPlanetaryResources,
                "PlanetId,StateJson",
                reader => new(reader.GetInt32(1), reader.GetString(2)),
                state => new(state.PlanetId),
                indexes: [],
                primaryColumn: "PlanetId",
                rowIdIsKey: true
            )
        );

    private static void ProjectPlanetaryResources(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyPlanetaryResources>> changes)
    {
        foreach (var batch in changes.Where(change => change.Value is null).Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldPlanetaryResources WHERE PlanetId IN (SELECT value FROM json_each({deleted}))");
        }
        foreach (var batch in changes.Where(change => change.Value is not null).Select(change => change.Value).Chunk(ProjectionBatchSize))
        {
            string rows = JsonSerializer.Serialize(batch);
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldPlanetaryResources(PlanetId, StateJson)
                SELECT json_extract(value,'$.PlanetId'), json_extract(value,'$.StateJson') FROM json_each({rows}) WHERE 1
                ON CONFLICT(PlanetId) DO UPDATE SET StateJson=excluded.StateJson
                """
            );
        }
    }
}
