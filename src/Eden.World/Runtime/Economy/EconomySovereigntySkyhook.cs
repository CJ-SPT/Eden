using System.Text.Json;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Sovereignty;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomySovereigntySkyhook(
    long Id,
    int SystemId,
    long PlanetId,
    int CorporationId,
    bool Active,
    long OnlineAt,
    long UpdatedAt,
    long Secured,
    long Surplus,
    long? CollectionAccessGroupId,
    long? SiloId,
    long? TheftStartsAt,
    double? SiloShield,
    long? LinkedPilotId,
    long? LinkedShipId,
    long LinkStartedAt,
    long LinkEndsAt,
    int LinkAlertWave,
    long? WindowAlertAt,
    string OrbitalPolicy,
    bool NeedsOnlineNotice
);

internal sealed partial class ResidentEconomy
{
    private void RegisterSovereigntySkyhook() =>
        Register(
            new EconomyTable<SavedSovereigntySkyhook, EconomySovereigntySkyhook>(
                "WorldSovereigntySkyhook",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.SystemId,
                        row.PlanetId,
                        row.CorporationId,
                        row.Active,
                        row.OnlineAt,
                        row.UpdatedAt,
                        row.Secured,
                        row.Surplus,
                        row.CollectionAccessGroupId,
                        row.SiloId,
                        row.TheftStartsAt,
                        row.SiloShield,
                        row.LinkedPilotId,
                        row.LinkedShipId,
                        row.LinkStartedAt,
                        row.LinkEndsAt,
                        row.LinkAlertWave,
                        row.WindowAlertAt,
                        row.OrbitalPolicy,
                        row.NeedsOnlineNotice
                    ),
                state => new SavedSovereigntySkyhook
                {
                    Id = state.Id,
                    SystemId = state.SystemId,
                    PlanetId = state.PlanetId,
                    CorporationId = state.CorporationId,
                    Active = state.Active,
                    OnlineAt = state.OnlineAt,
                    UpdatedAt = state.UpdatedAt,
                    Secured = state.Secured,
                    Surplus = state.Surplus,
                    CollectionAccessGroupId = state.CollectionAccessGroupId,
                    SiloId = state.SiloId,
                    TheftStartsAt = state.TheftStartsAt,
                    SiloShield = state.SiloShield,
                    LinkedPilotId = state.LinkedPilotId,
                    LinkedShipId = state.LinkedShipId,
                    LinkStartedAt = state.LinkStartedAt,
                    LinkEndsAt = state.LinkEndsAt,
                    LinkAlertWave = state.LinkAlertWave,
                    WindowAlertAt = state.WindowAlertAt,
                    OrbitalPolicy = state.OrbitalPolicy,
                    NeedsOnlineNotice = state.NeedsOnlineNotice,
                },
                ProjectSovereigntySkyhook,
                "Id,SystemId,PlanetId,CorporationId,Active,OnlineAt,UpdatedAt,Secured,Surplus,CollectionAccessGroupId,"
                    + "SiloId,TheftStartsAt,SiloShield,LinkedPilotId,LinkedShipId,LinkStartedAt,LinkEndsAt,"
                    + "LinkAlertWave,WindowAlertAt,OrbitalPolicy,NeedsOnlineNotice",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetInt64(3),
                        reader.GetInt32(4),
                        reader.GetBoolean(5),
                        reader.GetInt64(6),
                        reader.GetInt64(7),
                        reader.GetInt64(8),
                        reader.GetInt64(9),
                        reader.IsDBNull(10) ? null : reader.GetInt64(10),
                        reader.IsDBNull(11) ? null : reader.GetInt64(11),
                        reader.IsDBNull(12) ? null : reader.GetInt64(12),
                        reader.IsDBNull(13) ? null : reader.GetDouble(13),
                        reader.IsDBNull(14) ? null : reader.GetInt64(14),
                        reader.IsDBNull(15) ? null : reader.GetInt64(15),
                        reader.GetInt64(16),
                        reader.GetInt64(17),
                        reader.GetInt32(18),
                        reader.IsDBNull(19) ? null : reader.GetInt64(19),
                        reader.GetString(20),
                        reader.GetBoolean(21)
                    ),
                state => new(state.Id),
                indexes:
                [
                    new("SystemId", row => row.SystemId),
                    new("PlanetId", row => row.PlanetId),
                    new("SiloId", row => row.SiloId, indexNull: false),
                    new("LinkedShipId", row => row.LinkedShipId, indexNull: false),
                ],
                primaryColumn: "Id"
            )
        );

    private static void ProjectSovereigntySkyhook(WorldDbContext world, IReadOnlyList<EconomyChange<EconomySovereigntySkyhook>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldSovereigntySkyhook WHERE Id IN (SELECT value FROM json_each({removed}))");
            string rows = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldSovereigntySkyhook(
                    Id,SystemId,PlanetId,CorporationId,Active,OnlineAt,UpdatedAt,Secured,Surplus,CollectionAccessGroupId,
                    SiloId, TheftStartsAt, SiloShield, LinkedPilotId, LinkedShipId, LinkStartedAt, LinkEndsAt,
                    LinkAlertWave, WindowAlertAt, OrbitalPolicy, NeedsOnlineNotice
                )
                SELECT
                    json_extract(value,'$.Id'),
                    json_extract(value,'$.SystemId'),
                    json_extract(value,'$.PlanetId'),
                    json_extract(value,'$.CorporationId'),
                    json_extract(value,'$.Active'),
                    json_extract(value,'$.OnlineAt'),
                    json_extract(value,'$.UpdatedAt'),
                    json_extract(value,'$.Secured'),
                    json_extract(value,'$.Surplus'),
                    json_extract(value,'$.CollectionAccessGroupId'),
                    json_extract(value,'$.SiloId'),
                    json_extract(value,'$.TheftStartsAt'),
                    json_extract(value,'$.SiloShield'),
                    json_extract(value,'$.LinkedPilotId'),
                    json_extract(value,'$.LinkedShipId'),
                    json_extract(value,'$.LinkStartedAt'),
                    json_extract(value,'$.LinkEndsAt'),
                    json_extract(value,'$.LinkAlertWave'),
                    json_extract(value,'$.WindowAlertAt'),
                    json_extract(value,'$.OrbitalPolicy'),
                    json_extract(value,'$.NeedsOnlineNotice')
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET
                    SystemId=excluded.SystemId,
                    PlanetId=excluded.PlanetId,
                    CorporationId=excluded.CorporationId,
                    Active=excluded.Active,
                    OnlineAt=excluded.OnlineAt,
                    UpdatedAt=excluded.UpdatedAt,
                    Secured=excluded.Secured,
                    Surplus=excluded.Surplus,
                    CollectionAccessGroupId=excluded.CollectionAccessGroupId,
                    SiloId=excluded.SiloId,
                    TheftStartsAt=excluded.TheftStartsAt,
                    SiloShield=excluded.SiloShield,
                    LinkedPilotId=excluded.LinkedPilotId,
                    LinkedShipId=excluded.LinkedShipId,
                    LinkStartedAt=excluded.LinkStartedAt,
                    LinkEndsAt=excluded.LinkEndsAt,
                    LinkAlertWave=excluded.LinkAlertWave,
                    WindowAlertAt=excluded.WindowAlertAt,
                    OrbitalPolicy=excluded.OrbitalPolicy,
                    NeedsOnlineNotice=excluded.NeedsOnlineNotice
                """
            );
        }
    }
}
