using System.Text.Json;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Tournaments;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record TournamentJourneyRow(
        long PilotId,
        long ShipId,
        long? MatchId,
        TournamentSide? Side,
        int ArenaSystemId,
        int OriginStationId,
        long ArrivedAt
    );

    private void RegisterTournamentJourneys() =>
        Register(
            new EconomyTable<SavedTournamentJourney, TournamentJourneyRow>(
                "WorldTournamentJourney",
                row => new(row.PilotId),
                row => new(row.PilotId, row.ShipId, row.MatchId, row.Side, row.ArenaSystemId, row.OriginStationId, row.ArrivedAt),
                row =>
                    new()
                    {
                        PilotId = row.PilotId,
                        ShipId = row.ShipId,
                        MatchId = row.MatchId,
                        Side = row.Side,
                        ArenaSystemId = row.ArenaSystemId,
                        OriginStationId = row.OriginStationId,
                        ArrivedAt = row.ArrivedAt,
                    },
                ProjectTournamentJourneys,
                "PilotId,ShipId,MatchId,Side,ArenaSystemId,OriginStationId,ArrivedAt",
                row =>
                    new(
                        row.GetInt64(1),
                        row.GetInt64(2),
                        row.IsDBNull(3) ? null : row.GetInt64(3),
                        row.IsDBNull(4) ? null : (TournamentSide)row.GetInt32(4),
                        row.GetInt32(5),
                        row.GetInt32(6),
                        row.GetInt64(7)
                    ),
                row => new(row.PilotId),
                primaryColumn: "PilotId"
            )
        );

    private static void ProjectTournamentJourneys(WorldDbContext world, IReadOnlyList<EconomyChange<TournamentJourneyRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<TournamentJourneyRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldTournamentJourney WHERE PilotId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldTournamentJourney(PilotId,ShipId,MatchId,Side,ArenaSystemId,OriginStationId,ArrivedAt)
                SELECT value->>'$.PilotId',value->>'$.ShipId',value->>'$.MatchId',value->>'$.Side',
                    value->>'$.ArenaSystemId',value->>'$.OriginStationId',value->>'$.ArrivedAt'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(PilotId) DO UPDATE SET ShipId=excluded.ShipId,
                    MatchId=excluded.MatchId,Side=excluded.Side,ArenaSystemId=excluded.ArenaSystemId,
                    OriginStationId=excluded.OriginStationId,ArrivedAt=excluded.ArrivedAt;
                """
            );
        }
    }
}
