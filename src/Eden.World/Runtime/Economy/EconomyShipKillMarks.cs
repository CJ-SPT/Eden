using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EconomyShipMarks(long ShipId, int PlayerKills);

    private void RegisterShipKillMarks() =>
        Register(
            new EconomyTable<SavedShipKillMarks, EconomyShipMarks>(
                "WorldShipKillMarks",
                row => new(row.ShipId),
                row => new(row.ShipId, row.PlayerKills),
                state => new() { ShipId = state.ShipId, PlayerKills = state.PlayerKills },
                ProjectShipKillMarks,
                "ShipId,PlayerKills",
                reader => new(reader.GetInt64(1), reader.GetInt32(2)),
                state => new(state.ShipId),
                primaryColumn: "ShipId",
                rowIdIsKey: true
            )
        );

    private static void ProjectShipKillMarks(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyShipMarks>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = batch.Where(change => change.Value is null).Select(change => change.Key.Id).ToArray();
            if (removed.Length > 0)
            {
                string ids = JsonSerializer.Serialize(removed);
                world.Database.ExecuteSql($"DELETE FROM WorldShipKillMarks WHERE ShipId IN (SELECT value FROM json_each({ids}))");
            }

            var rows = batch.Select(change => change.Value).OfType<EconomyShipMarks>().ToArray();
            if (rows.Length > 0)
            {
                string values = JsonSerializer.Serialize(rows);
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldShipKillMarks(ShipId,PlayerKills)
                    SELECT json_extract(value,'$.ShipId'),json_extract(value,'$.PlayerKills') FROM json_each({values}) WHERE 1
                    ON CONFLICT(ShipId) DO UPDATE SET PlayerKills=excluded.PlayerKills
                    """
                );
            }
        }
    }
}
