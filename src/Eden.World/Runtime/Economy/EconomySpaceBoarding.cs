using System.Collections.Concurrent;
using System.Text.Json;
using Eden.Data.World.Docking;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyVacantShip(long ShipId, int SystemId, long DepartedAt, double VelocityX, double VelocityY, double VelocityZ);

internal sealed record EconomyPilotSpaceBoarding(long PilotId, long ReadyAt);

internal sealed partial class ResidentEconomy
{
    private readonly ConcurrentDictionary<long, byte> _vacantShipIdentities = new();

    internal bool IsVacantShip(long ship) => _vacantShipIdentities.ContainsKey(ship);

    private void VacancyChanged(EconomyVacantShip? before, EconomyVacantShip? after)
    {
        if (before is null && after is not null)
        {
            _vacantShipIdentities.TryAdd(after.ShipId, 0);
        }
        else if (before is not null && after is null)
        {
            _vacantShipIdentities.TryRemove(before.ShipId, out _);
        }
    }

    private void RegisterSpaceBoarding()
    {
        Register(
            new EconomyTable<SavedVacantShip, EconomyVacantShip>(
                "WorldVacantShip",
                row => new(row.ShipId),
                row => new(row.ShipId, row.SystemId, row.DepartedAt, row.VelocityX, row.VelocityY, row.VelocityZ),
                state => new SavedVacantShip
                {
                    ShipId = state.ShipId,
                    SystemId = state.SystemId,
                    DepartedAt = state.DepartedAt,
                    VelocityX = state.VelocityX,
                    VelocityY = state.VelocityY,
                    VelocityZ = state.VelocityZ,
                },
                ProjectVacantShip,
                "ShipId,SystemId,DepartedAt,VelocityX,VelocityY,VelocityZ",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt32(2),
                        reader.GetInt64(3),
                        reader.GetDouble(4),
                        reader.GetDouble(5),
                        reader.GetDouble(6)
                    ),
                state => new(state.ShipId),
                indexes: [new(nameof(SavedVacantShip.SystemId), row => row.SystemId)],
                changed: VacancyChanged,
                primaryColumn: "ShipId",
                rowIdIsKey: true
            )
        );
        Register(
            new EconomyTable<SavedPilotSpaceBoarding, EconomyPilotSpaceBoarding>(
                "WorldPilotSpaceBoarding",
                row => new(row.PilotId),
                row => new(row.PilotId, row.ReadyAt),
                state => new SavedPilotSpaceBoarding { PilotId = state.PilotId, ReadyAt = state.ReadyAt },
                ProjectPilotSpaceBoarding,
                "PilotId,ReadyAt",
                reader => new(reader.GetInt64(1), reader.GetInt64(2)),
                state => new(state.PilotId),
                primaryColumn: "PilotId",
                rowIdIsKey: true
            )
        );
    }

    private static void ProjectVacantShip(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyVacantShip>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string deleted = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldVacantShip WHERE ShipId IN (SELECT value FROM json_each({deleted}))");
            }
            var rows = batch.Where(change => change.Value is not null).Select(change => change.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldVacantShip(ShipId,SystemId,DepartedAt,VelocityX,VelocityY,VelocityZ)
                    SELECT json_extract(value,'$.ShipId'),json_extract(value,'$.SystemId'),json_extract(value,'$.DepartedAt'),
                        json_extract(value,'$.VelocityX'),json_extract(value,'$.VelocityY'),json_extract(value,'$.VelocityZ')
                    FROM json_each({values}) WHERE 1
                    ON CONFLICT(ShipId) DO UPDATE SET SystemId=excluded.SystemId,DepartedAt=excluded.DepartedAt,
                        VelocityX=excluded.VelocityX,VelocityY=excluded.VelocityY,VelocityZ=excluded.VelocityZ
                    """
                );
            }
        }
    }

    private static void ProjectPilotSpaceBoarding(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyPilotSpaceBoarding>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string deleted = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldPilotSpaceBoarding WHERE PilotId IN (SELECT value FROM json_each({deleted}))");
            }
            var rows = batch.Where(change => change.Value is not null).Select(change => change.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldPilotSpaceBoarding(PilotId,ReadyAt)
                    SELECT json_extract(value,'$.PilotId'),json_extract(value,'$.ReadyAt') FROM json_each({values}) WHERE 1
                    ON CONFLICT(PilotId) DO UPDATE SET ReadyAt=excluded.ReadyAt
                    """
                );
            }
        }
    }
}
