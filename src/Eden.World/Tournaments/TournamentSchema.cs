using System.Text.Json;
using Eden.Data.World.Tournaments;
using Eden.Gameplay.Tournaments;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Tournaments;

internal static class TournamentSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedTournamentMatch>();
        row.ToTable("WorldTournamentMatch").HasKey(match => match.Id);
        row.Property(match => match.State)
            .HasConversion(
                state => JsonSerializer.Serialize(state, (JsonSerializerOptions?)null),
                state => JsonSerializer.Deserialize<TournamentMatchState>(state, (JsonSerializerOptions?)null)!
            );
        model.Entity<SavedTournamentJourney>().ToTable("WorldTournamentJourney").HasKey(journey => journey.PilotId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldTournamentMatch(
                Id INTEGER PRIMARY KEY, TournamentId INTEGER NOT NULL, SeriesId INTEGER NOT NULL,
                SystemId INTEGER NOT NULL, State TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldTournamentJourney(
                PilotId INTEGER PRIMARY KEY, ShipId INTEGER NOT NULL, MatchId INTEGER, Side INTEGER,
                ArenaSystemId INTEGER NOT NULL, OriginStationId INTEGER NOT NULL, ArrivedAt INTEGER NOT NULL);
            """
        );
}
