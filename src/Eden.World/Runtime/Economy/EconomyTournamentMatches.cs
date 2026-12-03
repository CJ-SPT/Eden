using System.Text.Json;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Tournaments;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record TournamentMatchRow(long Id, int TournamentId, int SeriesId, int SystemId, TournamentMatchState State);

    private void RegisterTournamentMatches() =>
        Register(
            new EconomyTable<SavedTournamentMatch, TournamentMatchRow>(
                "WorldTournamentMatch",
                row => new(row.Id),
                row => new(row.Id, row.TournamentId, row.SeriesId, row.SystemId, row.State),
                row =>
                    new()
                    {
                        Id = row.Id,
                        TournamentId = row.TournamentId,
                        SeriesId = row.SeriesId,
                        SystemId = row.SystemId,
                        State = row.State,
                    },
                ProjectTournamentMatches,
                "Id,TournamentId,SeriesId,SystemId,State",
                row =>
                    new(
                        row.GetInt64(1),
                        row.GetInt32(2),
                        row.GetInt32(3),
                        row.GetInt32(4),
                        JsonSerializer.Deserialize<TournamentMatchState>(row.GetString(5))!
                    ),
                row => new(row.Id)
            )
        );

    private static void ProjectTournamentMatches(WorldDbContext world, IReadOnlyList<EconomyChange<TournamentMatchRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<TournamentMatchRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldTournamentMatch WHERE Id IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldTournamentMatch(Id,TournamentId,SeriesId,SystemId,State)
                SELECT value->>'$.Id',value->>'$.TournamentId',value->>'$.SeriesId',value->>'$.SystemId',value->>'$.State'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(Id) DO UPDATE SET State=excluded.State;
                """
            );
        }
    }
}
