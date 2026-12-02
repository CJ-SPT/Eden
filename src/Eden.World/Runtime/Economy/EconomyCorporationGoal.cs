using System.Text.Json;
using Eden.Data.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyCorporationGoal(long Id, int CorporationId, string DataJson, long ContributionKey, bool HasDeadline);

internal sealed record EconomyCorporationGoalContributor(long GoalId, long PilotId, string DataJson);

internal sealed partial class ResidentEconomy
{
    private void RegisterCorporationGoals() =>
        Register(
            new EconomyTable<SavedCorporationGoal, EconomyCorporationGoal>(
                "WorldCorporationGoal",
                row => new(row.Id),
                row => new(row.Id, row.CorporationId, row.DataJson, row.ContributionKey, row.HasDeadline),
                state => new SavedCorporationGoal
                {
                    Id = state.Id,
                    CorporationId = state.CorporationId,
                    DataJson = state.DataJson,
                    ContributionKey = state.ContributionKey,
                    HasDeadline = state.HasDeadline,
                },
                ProjectCorporationGoals,
                "Id,CorporationId,DataJson,ContributionKey,HasDeadline",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetString(3), reader.GetInt64(4), reader.GetBoolean(5)),
                state => new(state.Id),
                indexes:
                [
                    new("CorporationId", row => row.CorporationId),
                    new("ContributionKey", row => row.ContributionKey),
                    new("HasDeadline", row => row.HasDeadline),
                ],
                primaryColumn: "Id"
            )
        );

    private static void ProjectCorporationGoals(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyCorporationGoal>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldCorporationGoal WHERE Id IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldCorporationGoal(Id,CorporationId,DataJson,ContributionKey,HasDeadline)
                SELECT
                    json_extract(value,'$.Id'),
                    json_extract(value,'$.CorporationId'),
                    json_extract(value,'$.DataJson'),
                    json_extract(value,'$.ContributionKey'),
                    json_extract(value,'$.HasDeadline')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET
                    CorporationId=excluded.CorporationId,
                    DataJson=excluded.DataJson,
                    ContributionKey=excluded.ContributionKey,
                    HasDeadline=excluded.HasDeadline
                """
            );
        }
    }

    private void RegisterCorporationGoalContributors() =>
        Register(
            new EconomyTable<SavedCorporationGoalContributor, EconomyCorporationGoalContributor>(
                "WorldCorporationGoalContributor",
                row => new(row.GoalId, row.PilotId),
                row => new(row.GoalId, row.PilotId, row.DataJson),
                state => new SavedCorporationGoalContributor
                {
                    GoalId = state.GoalId,
                    PilotId = state.PilotId,
                    DataJson = state.DataJson,
                },
                ProjectCorporationGoalContributors,
                "GoalId,PilotId,DataJson",
                reader => new(reader.GetInt64(1), reader.GetInt64(2), reader.GetString(3)),
                state => new(state.GoalId, state.PilotId),
                indexes: [new("GoalId", row => row.GoalId), new("PilotId", row => row.PilotId)]
            )
        );

    private static void ProjectCorporationGoalContributors(
        WorldDbContext world,
        IReadOnlyList<EconomyChange<EconomyCorporationGoalContributor>> changes
    )
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldCorporationGoalContributor WHERE (GoalId,PilotId) IN (
                    SELECT json_extract(value,'$.Id'),json_extract(value,'$.Part') FROM json_each({removed}))
                """
            );
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldCorporationGoalContributor(GoalId,PilotId,DataJson)
                SELECT json_extract(value,'$.GoalId'),json_extract(value,'$.PilotId'),json_extract(value,'$.DataJson')
                  FROM json_each({rows}) WHERE 1
                ON CONFLICT(GoalId,PilotId) DO UPDATE SET DataJson=excluded.DataJson
                """
            );
        }
    }
}
