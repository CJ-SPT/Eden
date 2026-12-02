using System.Globalization;
using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    // Called while the live combat owner is held. Keep ordinary combat in its
    // object path unless an active project needs atomic damage settlement.
    internal bool TracksProjectDamage(long pilotId, long now)
    {
        var pilots = (EconomyTable<Pilot, EconomyPilot>)_tables[typeof(Pilot)];
        if (pilots.Snapshot(new(pilotId)) is not { AccountId: > 0 } pilot)
        {
            return false;
        }

        const ProjectContributionKind kind = ProjectContributionKind.DamageShip;
        var goals = (EconomyTable<SavedCorporationGoal, EconomyCorporationGoal>)_tables[typeof(SavedCorporationGoal)];
        if (
            pilot.CorporationId >= CorporationRules.FirstCorporationId
            && goals.Indexed(nameof(SavedCorporationGoal.ContributionKey), SavedCorporationGoal.Key(pilot.CorporationId, kind)).Count > 0
        )
        {
            return true;
        }
        var entries = (EconomyTable<SavedFreelanceParticipation, FreelanceParticipantRow>)_tables[typeof(SavedFreelanceParticipation)];
        var projects = (EconomyTable<SavedFreelanceProject, FreelanceProjectRow>)_tables[typeof(SavedFreelanceProject)];
        foreach (var key in entries.Indexed(nameof(SavedFreelanceParticipation.ContributionPilotId), pilotId))
        {
            if (
                entries.Snapshot(key) is { } entry
                && projects.Snapshot(new(entry.ProjectId)) is { Kind: kind, Deadline: long until }
                && until > now
            )
            {
                return true;
            }
        }
        return false;
    }

    private sealed record FreelanceProjectRow(
        long Id,
        int CorporationId,
        string Token,
        long? Deadline,
        ProjectContributionKind Kind,
        string DataJson
    );

    private sealed record FreelanceParticipantRow(
        long Id,
        long ProjectId,
        long PilotId,
        long ContributionPilotId,
        FreelanceParticipationState State,
        ulong Progress,
        ulong Redeemed,
        string FractionalProgress
    );

    private sealed record FreelanceDeliveryRow(long Id, long PilotId, string Token, uint Quantity);

    private void RegisterFreelanceProjects()
    {
        Register(
            new EconomyTable<SavedFreelanceProject, FreelanceProjectRow>(
                FreelanceProjectSchema.Projects,
                row => new(row.Id),
                row => new(row.Id, row.CorporationId, row.Token, row.Deadline, row.Kind, row.DataJson),
                row =>
                    new()
                    {
                        Id = row.Id,
                        CorporationId = row.CorporationId,
                        Token = row.Token,
                        Deadline = row.Deadline,
                        Kind = row.Kind,
                        DataJson = row.DataJson,
                    },
                (world, changes) => FreelanceProjection(world, changes, ProjectFreelanceJobs),
                "Id,CorporationId,Token,Deadline,Kind,DataJson",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetString(3),
                        reader.IsDBNull(4) ? null : reader.GetInt64(4),
                        (ProjectContributionKind)reader.GetInt32(5),
                        reader.GetString(6)
                    ),
                row => new(row.Id),
                indexes: [new("CorporationId", row => row.CorporationId), new("Token", row => row.Token)],
                primaryColumn: "Id"
            )
        );
        Register(
            new EconomyTable<SavedFreelanceParticipation, FreelanceParticipantRow>(
                FreelanceProjectSchema.Participants,
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.ProjectId,
                        row.PilotId,
                        row.ContributionPilotId,
                        row.State,
                        row.Progress,
                        row.Redeemed,
                        row.FractionalProgress.ToString(CultureInfo.InvariantCulture)
                    ),
                row =>
                    new()
                    {
                        Id = row.Id,
                        ProjectId = row.ProjectId,
                        PilotId = row.PilotId,
                        ContributionPilotId = row.ContributionPilotId,
                        State = row.State,
                        Progress = row.Progress,
                        Redeemed = row.Redeemed,
                        FractionalProgress = decimal.Parse(row.FractionalProgress, CultureInfo.InvariantCulture),
                    },
                (world, changes) => FreelanceProjection(world, changes, ProjectFreelanceParticipants),
                "Id,ProjectId,PilotId,ContributionPilotId,State,Progress,Redeemed,FractionalProgress",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetInt64(3),
                        reader.GetInt64(4),
                        (FreelanceParticipationState)reader.GetInt32(5),
                        (ulong)reader.GetInt64(6),
                        (ulong)reader.GetInt64(7),
                        reader.GetString(8)
                    ),
                row => new(row.Id),
                indexes:
                [
                    new("ProjectId", row => row.ProjectId),
                    new("PilotId", row => row.PilotId),
                    new("ContributionPilotId", row => row.ContributionPilotId),
                ],
                primaryColumn: "Id"
            )
        );
        Register(
            new EconomyTable<SavedFreelanceDelivery, FreelanceDeliveryRow>(
                FreelanceProjectSchema.Deliveries,
                row => new(row.Id),
                row => new(row.Id, row.PilotId, row.Token, row.Quantity),
                row =>
                    new()
                    {
                        Id = row.Id,
                        PilotId = row.PilotId,
                        Token = row.Token,
                        Quantity = row.Quantity,
                    },
                (world, changes) => FreelanceProjection(world, changes, ProjectFreelanceDeliveries),
                "Id,PilotId,Token,Quantity",
                reader => new(reader.GetInt64(1), reader.GetInt64(2), reader.GetString(3), (uint)reader.GetInt64(4)),
                row => new(row.Id),
                indexes: [new("Token", row => row.Token)],
                primaryColumn: "Id"
            )
        );
    }

    private static void FreelanceProjection<TRow>(
        WorldDbContext world,
        IReadOnlyList<EconomyChange<TRow>> changes,
        Action<WorldDbContext, string, string> project
    )
        where TRow : class
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            project(world, removed, rows);
        }
    }

    private static void ProjectFreelanceJobs(WorldDbContext world, string removed, string rows)
    {
        world.Database.ExecuteSql($"DELETE FROM WorldFreelanceProject WHERE Id IN (SELECT value FROM json_each({removed}))");
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldFreelanceProject(Id,CorporationId,Token,Deadline,Kind,DataJson)
            SELECT json_extract(value,'$.Id'),json_extract(value,'$.CorporationId'),json_extract(value,'$.Token'),
                json_extract(value,'$.Deadline'),json_extract(value,'$.Kind'),json_extract(value,'$.DataJson')
            FROM json_each({rows}) WHERE 1
            ON CONFLICT(Id) DO UPDATE SET CorporationId=excluded.CorporationId,Token=excluded.Token,Deadline=excluded.Deadline,
                Kind=excluded.Kind,DataJson=excluded.DataJson
            """
        );
    }

    private static void ProjectFreelanceParticipants(WorldDbContext world, string removed, string rows)
    {
        world.Database.ExecuteSql($"DELETE FROM WorldFreelanceParticipation WHERE Id IN (SELECT value FROM json_each({removed}))");
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldFreelanceParticipation(Id,ProjectId,PilotId,ContributionPilotId,State,Progress,Redeemed,FractionalProgress)
            SELECT json_extract(value,'$.Id'),json_extract(value,'$.ProjectId'),json_extract(value,'$.PilotId'),
                json_extract(value,'$.ContributionPilotId'),json_extract(value,'$.State'),json_extract(value,'$.Progress'),
                json_extract(value,'$.Redeemed'),
                json_extract(value,'$.FractionalProgress')
            FROM json_each({rows}) WHERE 1
            ON CONFLICT(Id) DO UPDATE SET ContributionPilotId=excluded.ContributionPilotId,
                State=excluded.State,Progress=excluded.Progress,Redeemed=excluded.Redeemed,
                FractionalProgress=excluded.FractionalProgress
            """
        );
    }

    private static void ProjectFreelanceDeliveries(WorldDbContext world, string removed, string rows)
    {
        world.Database.ExecuteSql($"DELETE FROM WorldFreelanceDelivery WHERE Id IN (SELECT value FROM json_each({removed}))");
        world.Database.ExecuteSql(
            $"""
            INSERT INTO WorldFreelanceDelivery(Id,PilotId,Token,Quantity)
            SELECT json_extract(value,'$.Id'),json_extract(value,'$.PilotId'),json_extract(value,'$.Token'),
                json_extract(value,'$.Quantity')
            FROM json_each({rows}) WHERE 1
            ON CONFLICT(Id) DO UPDATE SET Quantity=excluded.Quantity
            """
        );
    }
}
