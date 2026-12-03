using System.Text.Json;
using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterVoidSpace() =>
        Register(
            new EconomyTable<SavedVoidSpaceRun, VoidSpaceRun>(
                "WorldVoidSpaceRun",
                row => new(row.PilotId),
                row => row.State,
                row => new() { PilotId = row.PilotId, State = row },
                ProjectVoidSpace,
                "PilotId,State",
                row => VoidSpaceSchema.Deserialize(row.GetString(2)),
                row => new(row.PilotId),
                primaryColumn: "PilotId"
            )
        );

    private static void ProjectVoidSpace(WorldDbContext world, IReadOnlyList<EconomyChange<VoidSpaceRun>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            var removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            var rows = JsonSerializer.Serialize(
                batch
                    .Select(change => change.Value)
                    .OfType<VoidSpaceRun>()
                    .Select(run => new { run.PilotId, State = VoidSpaceSchema.Serialize(run) })
            );
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldVoidSpaceRun WHERE PilotId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldVoidSpaceRun(PilotId,State)
                SELECT value->>'$.PilotId',value->>'$.State' FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId) DO UPDATE SET State=excluded.State;
                """
            );
        }
    }
}
