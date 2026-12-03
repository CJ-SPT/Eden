using Eden.Data.World.Exploration;
using Eden.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterAbyssalPlaytest() =>
        Register(
            new EconomyTable<SavedAbyssalPlaytest, AbyssalPlaytestState>(
                "WorldAbyssalPlaytest",
                row => new(row.Slot),
                row => row.State,
                state => new() { Slot = AbyssalPlaytestStore.Slot, State = state },
                ProjectAbyssalPlaytest,
                "Slot,State",
                row => AbyssalPlaytestSchema.Deserialize(row.GetString(2)),
                _ => new(AbyssalPlaytestStore.Slot),
                primaryColumn: "Slot"
            )
        );

    private static void ProjectAbyssalPlaytest(WorldDbContext world, IReadOnlyList<EconomyChange<AbyssalPlaytestState>> changes)
    {
        foreach (var change in changes)
        {
            int slot = AbyssalPlaytestStore.Slot;
            if (change.Value is { } state)
            {
                world.Database.ExecuteSql(
                    $"""
                    INSERT INTO WorldAbyssalPlaytest(Slot,State) VALUES({slot},{AbyssalPlaytestSchema.Serialize(state)})
                    ON CONFLICT(Slot) DO UPDATE SET State=excluded.State;
                    """
                );
            }
            else
            {
                world.Database.ExecuteSql($"DELETE FROM WorldAbyssalPlaytest WHERE Slot={slot}");
            }
        }
    }
}
