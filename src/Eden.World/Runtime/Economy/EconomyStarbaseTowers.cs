using System.Text.Json;
using Eden.Data.World.Structures;
using Eden.Gameplay.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record StarbaseFieldRow(
        long TowerId,
        long BallId,
        bool AllowCorporation,
        bool AllowAlliance,
        string PasswordSalt,
        string PasswordVerifier
    );

    private sealed record StarbasePermissionsRow(long TowerId, StarbasePermissions Flags);

    private sealed record StarbaseTowerRow(
        long Id,
        int TypeId,
        int CorporationId,
        int SystemId,
        int? MoonId,
        double X,
        double Y,
        double Z,
        StarbasePositionState State,
        long? StartedAt,
        long? EndsAt,
        long? NextFuelAt,
        bool ShowFuelInCalendar,
        bool SendFuelNotifications,
        long? FuelCalendarEventId,
        bool FuelAlertSent
    );

    private void RegisterStarbaseTowers() =>
        Register(
            new EconomyTable<SavedStarbaseTower, StarbaseTowerRow>(
                "WorldStarbaseTower",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.TypeId,
                        row.CorporationId,
                        row.SystemId,
                        row.MoonId,
                        row.X,
                        row.Y,
                        row.Z,
                        row.State,
                        row.StartedAt,
                        row.EndsAt,
                        row.NextFuelAt,
                        row.ShowFuelInCalendar,
                        row.SendFuelNotifications,
                        row.FuelCalendarEventId,
                        row.FuelAlertSent
                    ),
                row =>
                    new()
                    {
                        Id = row.Id,
                        TypeId = row.TypeId,
                        CorporationId = row.CorporationId,
                        SystemId = row.SystemId,
                        MoonId = row.MoonId,
                        X = row.X,
                        Y = row.Y,
                        Z = row.Z,
                        State = row.State,
                        StartedAt = row.StartedAt,
                        EndsAt = row.EndsAt,
                        NextFuelAt = row.NextFuelAt,
                        ShowFuelInCalendar = row.ShowFuelInCalendar,
                        SendFuelNotifications = row.SendFuelNotifications,
                        FuelCalendarEventId = row.FuelCalendarEventId,
                        FuelAlertSent = row.FuelAlertSent,
                    },
                ProjectStarbaseTowers,
                "Id,TypeId,CorporationId,SystemId,MoonId,X,Y,Z,State,StartedAt,EndsAt,NextFuelAt,"
                    + "ShowFuelInCalendar,SendFuelNotifications,FuelCalendarEventId,FuelAlertSent",
                row =>
                    new(
                        row.GetInt64(1),
                        row.GetInt32(2),
                        row.GetInt32(3),
                        row.GetInt32(4),
                        row.IsDBNull(5) ? null : row.GetInt32(5),
                        row.GetDouble(6),
                        row.GetDouble(7),
                        row.GetDouble(8),
                        (StarbasePositionState)row.GetInt32(9),
                        row.IsDBNull(10) ? null : row.GetInt64(10),
                        row.IsDBNull(11) ? null : row.GetInt64(11),
                        row.IsDBNull(12) ? null : row.GetInt64(12),
                        row.GetBoolean(13),
                        row.GetBoolean(14),
                        row.IsDBNull(15) ? null : row.GetInt64(15),
                        row.GetBoolean(16)
                    ),
                row => new(row.Id),
                indexes:
                [
                    new(nameof(SavedStarbaseTower.SystemId), row => row.SystemId),
                    new(nameof(SavedStarbaseTower.CorporationId), row => row.CorporationId),
                ]
            )
        );

    private void RegisterStarbaseForceFields() =>
        Register(
            new EconomyTable<SavedStarbaseForceField, StarbaseFieldRow>(
                "WorldStarbaseForceField",
                field => new(field.TowerId),
                field =>
                    new(
                        field.TowerId,
                        field.BallId,
                        field.AllowCorporation,
                        field.AllowAlliance,
                        field.PasswordSalt,
                        field.PasswordVerifier
                    ),
                field => new SavedStarbaseForceField
                {
                    TowerId = field.TowerId,
                    BallId = field.BallId,
                    AllowCorporation = field.AllowCorporation,
                    AllowAlliance = field.AllowAlliance,
                    PasswordSalt = field.PasswordSalt,
                    PasswordVerifier = field.PasswordVerifier,
                },
                ProjectStarbaseForceFields,
                "TowerId,BallId,AllowCorporation,AllowAlliance,PasswordSalt,PasswordVerifier",
                row => new(row.GetInt64(1), row.GetInt64(2), row.GetBoolean(3), row.GetBoolean(4), row.GetString(5), row.GetString(6)),
                row => new(row.TowerId),
                primaryColumn: "TowerId"
            )
        );

    private static void ProjectStarbaseForceFields(WorldDbContext world, IReadOnlyList<EconomyChange<StarbaseFieldRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<StarbaseFieldRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseForceField WHERE TowerId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldStarbaseForceField(TowerId,BallId,AllowCorporation,AllowAlliance,PasswordSalt,PasswordVerifier)
                SELECT value->>'$.TowerId',value->>'$.BallId',value->>'$.AllowCorporation',value->>'$.AllowAlliance',
                       value->>'$.PasswordSalt',value->>'$.PasswordVerifier' FROM json_each({rows}) WHERE 1
                ON CONFLICT(TowerId) DO UPDATE SET AllowCorporation=excluded.AllowCorporation,AllowAlliance=excluded.AllowAlliance,
                    PasswordSalt=excluded.PasswordSalt,PasswordVerifier=excluded.PasswordVerifier;
                """
            );
        }
    }

    private void RegisterStarbasePermissions() =>
        Register(
            new EconomyTable<SavedStarbasePermissions, StarbasePermissionsRow>(
                "WorldStarbasePermissions",
                row => new(row.TowerId),
                row => new(row.TowerId, row.Snapshot()),
                row =>
                {
                    SavedStarbasePermissions result = new() { TowerId = row.TowerId };
                    result.Apply(row.Flags);
                    return result;
                },
                ProjectStarbasePermissions,
                "TowerId,Anchor,Unanchor,Online,Offline,ReadOrDeposit,Withdraw",
                reader =>
                    new(
                        reader.GetInt64(1),
                        new(
                            (StarbaseAccessLevel)reader.GetInt32(2),
                            (StarbaseAccessLevel)reader.GetInt32(3),
                            (StarbaseAccessLevel)reader.GetInt32(4),
                            (StarbaseAccessLevel)reader.GetInt32(5),
                            (StarbaseAccessLevel)reader.GetInt32(6),
                            (StarbaseAccessLevel)reader.GetInt32(7)
                        )
                    ),
                row => new(row.TowerId),
                primaryColumn: "TowerId"
            )
        );

    private static void ProjectStarbasePermissions(WorldDbContext world, IReadOnlyList<EconomyChange<StarbasePermissionsRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<StarbasePermissionsRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbasePermissions WHERE TowerId IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldStarbasePermissions(TowerId,Anchor,Unanchor,Online,Offline,ReadOrDeposit,Withdraw)
                SELECT value->>'$.TowerId',value->>'$.Flags.Anchor',value->>'$.Flags.Unanchor',value->>'$.Flags.Online',
                       value->>'$.Flags.Offline',value->>'$.Flags.ReadOrDeposit',value->>'$.Flags.Withdraw'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(TowerId) DO UPDATE SET Anchor=excluded.Anchor,
                    Unanchor=excluded.Unanchor,Online=excluded.Online,Offline=excluded.Offline,
                    ReadOrDeposit=excluded.ReadOrDeposit,Withdraw=excluded.Withdraw;
                """
            );
        }
    }

    private static void ProjectStarbaseTowers(WorldDbContext world, IReadOnlyList<EconomyChange<StarbaseTowerRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<StarbaseTowerRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldStarbaseTower WHERE Id IN (SELECT value FROM json_each({deleted}));
                INSERT INTO WorldStarbaseTower(
                    Id,TypeId,CorporationId,SystemId,MoonId,X,Y,Z,State,StartedAt,EndsAt,NextFuelAt,
                    ShowFuelInCalendar,SendFuelNotifications,FuelCalendarEventId,FuelAlertSent
                )
                SELECT value->>'$.Id',value->>'$.TypeId',value->>'$.CorporationId',value->>'$.SystemId',value->>'$.MoonId',
                       value->>'$.X',value->>'$.Y',value->>'$.Z',value->>'$.State',value->>'$.StartedAt',value->>'$.EndsAt',
                       value->>'$.NextFuelAt',value->>'$.ShowFuelInCalendar',value->>'$.SendFuelNotifications',
                       value->>'$.FuelCalendarEventId',value->>'$.FuelAlertSent'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(Id) DO UPDATE SET
                    MoonId=excluded.MoonId,X=excluded.X,Y=excluded.Y,Z=excluded.Z,State=excluded.State,
                    StartedAt=excluded.StartedAt,EndsAt=excluded.EndsAt,NextFuelAt=excluded.NextFuelAt,
                    ShowFuelInCalendar=excluded.ShowFuelInCalendar,SendFuelNotifications=excluded.SendFuelNotifications,
                    FuelCalendarEventId=excluded.FuelCalendarEventId,FuelAlertSent=excluded.FuelAlertSent;
                """
            );
        }
    }
}
