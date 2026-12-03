using Eden.Data.World.Mining;
using Eden.World.Mining;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private void RegisterNpcMiningFleets() =>
        Register(
            new EconomyTable<SavedNpcMiningFleet, SavedNpcMiningFleet>(
                "WorldNpcMiningFleet",
                row => new(row.EncounterId),
                row => row with { },
                row => row with { },
                ProjectNpcMiningFleets,
                "EncounterId,SystemId,PoolId,State",
                row =>
                    new()
                    {
                        EncounterId = row.GetInt64(1),
                        SystemId = row.GetInt32(2),
                        PoolId = row.GetInt32(3),
                        State = NpcMiningFleetSchema.Deserialize(row.GetString(4)),
                    },
                row => new(row.EncounterId),
                indexes: [new(nameof(SavedNpcMiningFleet.SystemId), row => row.SystemId)],
                primaryColumn: "EncounterId",
                rowIdIsKey: true
            )
        );

    private static void ProjectNpcMiningFleets(WorldDbContext world, IReadOnlyList<EconomyChange<SavedNpcMiningFleet>> changes)
    {
        foreach (var change in changes)
        {
            if (change.Value is not { } fleet)
            {
                world.Database.ExecuteSql($"DELETE FROM WorldNpcMiningFleet WHERE EncounterId = {change.Key.Id}");
                continue;
            }
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldNpcMiningFleet(EncounterId,SystemId,PoolId,State)
                VALUES({fleet.EncounterId},{fleet.SystemId},{fleet.PoolId},{NpcMiningFleetSchema.Serialize(fleet.State)})
                ON CONFLICT(EncounterId) DO UPDATE SET State=excluded.State;
                """
            );
        }
    }
}
