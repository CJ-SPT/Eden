using Eden.Data.World.Configuration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record MissionDialogStyleRow(long Id, bool Enabled);

    private void RegisterMissionDialogStyle() =>
        Register(
            new EconomyTable<SavedMissionDialogStyle, MissionDialogStyleRow>(
                "WorldMissionDialogStyle",
                row => new(row.Id),
                row => new(row.Id, row.Enabled),
                row => new() { Id = row.Id, Enabled = row.Enabled },
                ProjectMissionDialogStyle,
                "Id,Enabled",
                reader => new(reader.GetInt64(1), reader.GetBoolean(2)),
                row => new(row.Id)
            )
        );

    private static void ProjectMissionDialogStyle(WorldDbContext world, IReadOnlyList<EconomyChange<MissionDialogStyleRow>> changes)
    {
        foreach (var row in changes.Select(change => change.Value).OfType<MissionDialogStyleRow>())
        {
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldMissionDialogStyle(Id,Enabled) VALUES({row.Id},{row.Enabled})
                ON CONFLICT(Id) DO UPDATE SET Enabled=excluded.Enabled
                """
            );
        }
    }
}
