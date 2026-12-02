using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyProvingMatch(
    long Id,
    int SystemId,
    int ScheduleId,
    int MatchType,
    long EventClosesAt,
    bool NeedsPrizes,
    long Deadline,
    long? ReturnedBy,
    int? Winner,
    bool Active,
    string Participants
);

internal sealed partial class ResidentEconomy
{
    private void RegisterProvingMatches() =>
        Register(
            new EconomyTable<SavedProvingMatch, EconomyProvingMatch>(
                "WorldProvingMatch",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.SystemId,
                        row.ScheduleId,
                        row.MatchType,
                        row.EventClosesAt,
                        row.NeedsPrizes,
                        row.Deadline,
                        row.ReturnedBy,
                        row.Winner,
                        row.Active,
                        row.Participants
                    ),
                row => new SavedProvingMatch
                {
                    Id = row.Id,
                    SystemId = row.SystemId,
                    ScheduleId = row.ScheduleId,
                    MatchType = row.MatchType,
                    EventClosesAt = row.EventClosesAt,
                    NeedsPrizes = row.NeedsPrizes,
                    Deadline = row.Deadline,
                    ReturnedBy = row.ReturnedBy,
                    Winner = row.Winner,
                    Active = row.Active,
                    Participants = row.Participants,
                },
                ProjectProvingMatches,
                "Id,SystemId,ScheduleId,MatchType,EventClosesAt,NeedsPrizes,Deadline,ReturnedBy,Winner,Active,Participants",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetInt32(3),
                        reader.GetInt32(4),
                        reader.GetInt64(5),
                        reader.GetBoolean(6),
                        reader.GetInt64(7),
                        reader.IsDBNull(8) ? null : reader.GetInt64(8),
                        reader.IsDBNull(9) ? null : reader.GetInt32(9),
                        reader.GetBoolean(10),
                        reader.GetString(11)
                    ),
                row => new(row.Id),
                indexes:
                [
                    new("SystemId", row => row.SystemId),
                    new("ScheduleId", row => row.ScheduleId),
                    new("Active", row => row.Active),
                    new("NeedsPrizes", row => row.NeedsPrizes),
                ]
            )
        );

    private static void ProjectProvingMatches(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyProvingMatch>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldProvingMatch(
                    Id,SystemId,ScheduleId,MatchType,EventClosesAt,NeedsPrizes,Deadline,ReturnedBy,Winner,Active,Participants)
                SELECT json_extract(value,'$.Id'),json_extract(value,'$.SystemId'),json_extract(value,'$.ScheduleId'),
                    json_extract(value,'$.MatchType'),json_extract(value,'$.EventClosesAt'),json_extract(value,'$.NeedsPrizes'),
                    json_extract(value,'$.Deadline'),json_extract(value,'$.ReturnedBy'),
                    json_extract(value,'$.Winner'),json_extract(value,'$.Active'),json_extract(value,'$.Participants')
                FROM json_each({rows}) WHERE value IS NOT NULL
                ON CONFLICT(Id) DO UPDATE SET ReturnedBy=excluded.ReturnedBy,Winner=excluded.Winner,
                    Active=excluded.Active,Participants=excluded.Participants,NeedsPrizes=excluded.NeedsPrizes
                """
            );
        }
    }
}
