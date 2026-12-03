using System.Text.Json;
using Eden.Data.World.Combat;
using Eden.Gameplay.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record BountyRow(long OwnerId, PlayerBountyOwnerKind Kind, long PoolCents, long ClaimedCents, int Kills);

    private sealed record PlacementRow(long Id, long ActorId, long TargetId, PlayerBountyOwnerKind Kind, long Cents);

    private void RegisterPlayerBounties()
    {
        Register(
            new EconomyTable<SavedPlayerBounty, BountyRow>(
                "WorldPlayerBounty",
                row => new(row.OwnerId),
                row => new(row.OwnerId, row.Kind, row.PoolCents, row.ClaimedCents, row.Kills),
                row =>
                    new()
                    {
                        OwnerId = row.OwnerId,
                        Kind = row.Kind,
                        PoolCents = row.PoolCents,
                        ClaimedCents = row.ClaimedCents,
                        Kills = row.Kills,
                    },
                ProjectBountyPools,
                "OwnerId,Kind,PoolCents,ClaimedCents,Kills",
                row => new(row.GetInt64(1), (PlayerBountyOwnerKind)row.GetInt32(2), row.GetInt64(3), row.GetInt64(4), row.GetInt32(5)),
                row => new(row.OwnerId),
                indexes: [new(nameof(SavedPlayerBounty.Kind), row => row.Kind)],
                primaryColumn: "OwnerId"
            )
        );
        Register(
            new EconomyTable<SavedPlayerBountyPlacement, PlacementRow>(
                "WorldPlayerBountyPlacement",
                row => new(row.Id),
                row => new(row.Id, row.ActorId, row.TargetId, row.Kind, row.Cents),
                row =>
                    new()
                    {
                        Id = row.Id,
                        ActorId = row.ActorId,
                        TargetId = row.TargetId,
                        Kind = row.Kind,
                        Cents = row.Cents,
                    },
                ProjectBountyPlacements,
                "Id,ActorId,TargetId,Kind,Cents",
                row => new(row.GetInt64(1), row.GetInt64(2), row.GetInt64(3), (PlayerBountyOwnerKind)row.GetInt32(4), row.GetInt64(5)),
                row => new(row.Id),
                indexes:
                [
                    new(nameof(SavedPlayerBountyPlacement.ActorId), row => row.ActorId),
                    new(nameof(SavedPlayerBountyPlacement.TargetId), row => row.TargetId),
                ]
            )
        );
    }

    private static void ProjectBountyPools(WorldDbContext world, IReadOnlyList<EconomyChange<BountyRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(row => row.Value is null).Select(row => row.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(row => row.Value).OfType<BountyRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldPlayerBounty WHERE OwnerId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldPlayerBounty(OwnerId,Kind,PoolCents,ClaimedCents,Kills)
                SELECT value->>'$.OwnerId',value->>'$.Kind',value->>'$.PoolCents',value->>'$.ClaimedCents',value->>'$.Kills'
                FROM json_each({rows}) WHERE 1
                ON CONFLICT(OwnerId) DO UPDATE SET PoolCents=excluded.PoolCents,ClaimedCents=excluded.ClaimedCents,Kills=excluded.Kills;
                """
            );
        }
    }

    private static void ProjectBountyPlacements(WorldDbContext world, IReadOnlyList<EconomyChange<PlacementRow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(row => row.Value is null).Select(row => row.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(row => row.Value).OfType<PlacementRow>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldPlayerBountyPlacement WHERE Id IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldPlayerBountyPlacement(Id,ActorId,TargetId,Kind,Cents)
                SELECT value->>'$.Id',value->>'$.ActorId',value->>'$.TargetId',value->>'$.Kind',value->>'$.Cents'
                FROM json_each({rows}) WHERE 1 ON CONFLICT(Id) DO NOTHING;
                """
            );
        }
    }
}
