using System.Collections.Concurrent;
using System.Text.Json;
using Eden.Data.World.Flight;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyTravelFilament(
    long Id,
    long OwnerId,
    int SystemId,
    int DestinationId,
    int TraceTypeId,
    long ReadyAt,
    long ExpiresAt,
    double X,
    double Y,
    double Z,
    string Links
);

internal sealed partial class ResidentEconomy
{
    private readonly ConcurrentDictionary<int, int> _travelFilamentsBySystem = new();

    internal bool MayHaveTravelFilaments(int system) => !IsLoaded || _travelFilamentsBySystem.ContainsKey(system);

    private void TrackTravelFilamentSystem(EconomyTravelFilament? before, EconomyTravelFilament? after)
    {
        if (before is null && after is not null)
        {
            _travelFilamentsBySystem.AddOrUpdate(after.SystemId, 1, (_, count) => count + 1);
        }
        if (before is not null && after is null)
        {
            int count = _travelFilamentsBySystem[before.SystemId];
            if (count == 1)
            {
                _travelFilamentsBySystem.TryRemove(before.SystemId, out _);
            }
            else
            {
                _travelFilamentsBySystem[before.SystemId] = count - 1;
            }
        }
    }

    private void RegisterTravelFilaments() =>
        Register(
            new EconomyTable<SavedTravelFilament, EconomyTravelFilament>(
                "WorldTravelFilament",
                row => new(row.Id),
                row =>
                    new(
                        row.Id,
                        row.OwnerId,
                        row.SystemId,
                        row.DestinationId,
                        row.TraceTypeId,
                        row.ReadyAt,
                        row.ExpiresAt,
                        row.X,
                        row.Y,
                        row.Z,
                        row.Links
                    ),
                state => new SavedTravelFilament
                {
                    Id = state.Id,
                    OwnerId = state.OwnerId,
                    SystemId = state.SystemId,
                    DestinationId = state.DestinationId,
                    TraceTypeId = state.TraceTypeId,
                    ReadyAt = state.ReadyAt,
                    ExpiresAt = state.ExpiresAt,
                    X = state.X,
                    Y = state.Y,
                    Z = state.Z,
                    Links = state.Links,
                },
                ProjectTravelFilaments,
                "Id,OwnerId,SystemId,DestinationId,TraceTypeId,ReadyAt,ExpiresAt,X,Y,Z,Links",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetInt64(2),
                        reader.GetInt32(3),
                        reader.GetInt32(4),
                        reader.GetInt32(5),
                        reader.GetInt64(6),
                        reader.GetInt64(7),
                        reader.GetDouble(8),
                        reader.GetDouble(9),
                        reader.GetDouble(10),
                        reader.GetString(11)
                    ),
                state => new(state.Id),
                indexes: [new("SystemId", row => row.SystemId), new("OwnerId", row => row.OwnerId)],
                changed: TrackTravelFilamentSystem,
                rowIdIsKey: true
            )
        );

    private static void ProjectTravelFilaments(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyTravelFilament>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            long[] removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length != 0)
            {
                string ids = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldTravelFilament WHERE Id IN (SELECT value FROM json_each({ids}))");
            }
            var rows = batch.Where(change => change.Value is not null).Select(change => change.Value).ToArray();
            if (rows.Length != 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldTravelFilament(Id,OwnerId,SystemId,DestinationId,TraceTypeId,ReadyAt,ExpiresAt,X,Y,Z,Links)
                    SELECT json_extract(value,'$.Id'),json_extract(value,'$.OwnerId'),json_extract(value,'$.SystemId'),
                        json_extract(value,'$.DestinationId'),json_extract(value,'$.TraceTypeId'),json_extract(value,'$.ReadyAt'),
                        json_extract(value,'$.ExpiresAt'),json_extract(value,'$.X'),json_extract(value,'$.Y'),json_extract(value,'$.Z'),
                        json_extract(value,'$.Links')
                    FROM json_each({values}) WHERE 1
                    ON CONFLICT(Id) DO UPDATE SET Links=excluded.Links
                    """
                );
            }
        }
    }
}
