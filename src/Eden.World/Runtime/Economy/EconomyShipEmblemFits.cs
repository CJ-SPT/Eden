using System.Text.Json;
using Eden.Data.World.Docking;
using Eden.Gameplay.Market;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record EmblemFit(long ShipId, int BackendSlot, long PilotId, ShipEmblemKind Kind);

    private void RegisterShipEmblemFits() =>
        Register(
            new EconomyTable<SavedShipEmblemFit, EmblemFit>(
                "WorldShipEmblemFit",
                row => new(row.ShipId, row.BackendSlot),
                row => new(row.ShipId, row.BackendSlot, row.PilotId, row.Kind),
                state =>
                    new()
                    {
                        ShipId = state.ShipId,
                        BackendSlot = state.BackendSlot,
                        PilotId = state.PilotId,
                        Kind = state.Kind,
                    },
                ProjectShipEmblemFits,
                "ShipId,BackendSlot,PilotId,Kind",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetInt64(3), (ShipEmblemKind)reader.GetInt32(4)),
                state => new(state.ShipId, state.BackendSlot),
                indexes:
                [
                    new(nameof(SavedShipEmblemFit.ShipId), state => state.ShipId),
                    new(nameof(SavedShipEmblemFit.PilotId), state => state.PilotId),
                ],
                primaryColumn: null
            )
        );

    private static void ProjectShipEmblemFits(WorldDbContext world, IReadOnlyList<EconomyChange<EmblemFit>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EmblemFit>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldShipEmblemFit WHERE EXISTS (
                    SELECT 1 FROM json_each({removed})
                    WHERE ShipId=json_extract(value,'$.Id') AND BackendSlot=json_extract(value,'$.Part'));
                INSERT INTO WorldShipEmblemFit(ShipId,BackendSlot,PilotId,Kind)
                SELECT json_extract(value,'$.ShipId'),json_extract(value,'$.BackendSlot'),
                    json_extract(value,'$.PilotId'),json_extract(value,'$.Kind') FROM json_each({rows}) WHERE 1
                ON CONFLICT(ShipId,BackendSlot) DO UPDATE SET PilotId=excluded.PilotId,Kind=excluded.Kind;
                """
            );
        }
    }
}
