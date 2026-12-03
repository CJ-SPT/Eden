using Eden.Data.World.NodeGraphs;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterQaMapCheckpoints() =>
        Register(
            new EconomyTable<SavedQaMapCheckpoint, SavedQaMapCheckpoint>(
                "WorldQaMapCheckpoint",
                row => new(row.PilotId),
                row => row with { },
                row => row with { },
                ProjectQaMapCheckpoints,
                "PilotId,Checkpoint",
                row => new() { PilotId = row.GetInt64(1), Checkpoint = row.GetInt32(2) },
                row => new(row.PilotId),
                primaryColumn: "PilotId",
                rowIdIsKey: true
            )
        );

    private static void ProjectQaMapCheckpoints(WorldDbContext world, IReadOnlyList<EconomyChange<SavedQaMapCheckpoint>> changes)
    {
        foreach (var change in changes)
        {
            if (change.Value is { } row)
            {
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldQaMapCheckpoint(PilotId,Checkpoint) VALUES({row.PilotId},{row.Checkpoint})
                    ON CONFLICT(PilotId) DO UPDATE SET Checkpoint=excluded.Checkpoint;
                    """
                );
            }
            else
            {
                world.Database.ExecuteSql($"DELETE FROM WorldQaMapCheckpoint WHERE PilotId={change.Key.Id}");
            }
        }
    }
}
