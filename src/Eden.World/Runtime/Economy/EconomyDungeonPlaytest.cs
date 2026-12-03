using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterDungeonPlaytest() =>
        Register(
            new EconomyTable<SavedDungeonPlaytest, DungeonPlaytestRun>(
                "WorldDungeonPlaytest",
                row => new(row.Slot),
                row => row.Run,
                run => new() { Slot = DungeonPlaytestStore.Slot, Run = run },
                ProjectDungeonPlaytest,
                "Slot,Run",
                row => DungeonPlaytestSchema.Deserialize(row.GetString(2)),
                _ => new(DungeonPlaytestStore.Slot),
                primaryColumn: "Slot"
            )
        );

    private static void ProjectDungeonPlaytest(WorldDbContext world, IReadOnlyList<EconomyChange<DungeonPlaytestRun>> changes)
    {
        foreach (var change in changes)
        {
            int slot = DungeonPlaytestStore.Slot;
            if (change.Value is { } run)
            {
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldDungeonPlaytest(Slot,Run) VALUES({slot},{DungeonPlaytestSchema.Serialize(run)})
                    ON CONFLICT(Slot) DO UPDATE SET Run=excluded.Run;
                    """
                );
            }
            else
            {
                world.Database.ExecuteSql($"DELETE FROM WorldDungeonPlaytest WHERE Slot={slot}");
            }
        }
    }
}
