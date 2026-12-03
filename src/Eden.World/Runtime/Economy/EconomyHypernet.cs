using System.Text.Json;
using Eden.Data.World.Market;
using Eden.Gameplay.Market;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomyHypernetOffer(
    long Id,
    string LinkId,
    long OwnerId,
    int TypeId,
    HypernetStatus Status,
    long ExpiresAt,
    string Payload
);

internal sealed record EconomyHypernetEscrow(long ItemId, long OfferId);

internal sealed partial class ResidentEconomy
{
    private void RegisterHypernet()
    {
        Register(
            new EconomyTable<SavedHypernetOffer, EconomyHypernetOffer>(
                "WorldHypernetOffer",
                row => new(row.Id),
                row => new(row.Id, row.LinkId, row.OwnerId, row.TypeId, row.Status, row.ExpiresAt, row.Payload),
                state =>
                    new()
                    {
                        Id = state.Id,
                        LinkId = state.LinkId,
                        OwnerId = state.OwnerId,
                        TypeId = state.TypeId,
                        Status = state.Status,
                        ExpiresAt = state.ExpiresAt,
                        Payload = state.Payload,
                    },
                ProjectHypernetOffers,
                "Id,LinkId,OwnerId,TypeId,Status,ExpiresAt,Payload",
                reader =>
                    new(
                        reader.GetInt64(1),
                        reader.GetString(2),
                        reader.GetInt64(3),
                        reader.GetInt32(4),
                        (HypernetStatus)reader.GetInt32(5),
                        reader.GetInt64(6),
                        reader.GetString(7)
                    ),
                state => new(state.Id),
                indexes: [new("LinkId", row => row.LinkId), new("Status", row => row.Status), new("TypeId", row => row.TypeId)]
            )
        );
        Register(
            new EconomyTable<SavedHypernetEscrow, EconomyHypernetEscrow>(
                "WorldHypernetEscrow",
                row => new(row.ItemId),
                row => new(row.ItemId, row.OfferId),
                state => new() { ItemId = state.ItemId, OfferId = state.OfferId },
                ProjectHypernetEscrow,
                "ItemId,OfferId",
                reader => new(reader.GetInt64(1), reader.GetInt64(2)),
                state => new(state.ItemId),
                primaryColumn: "ItemId"
            )
        );
    }

    private static void ProjectHypernetOffers(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyHypernetOffer>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string values = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldHypernetOffer(Id,LinkId,OwnerId,TypeId,Status,ExpiresAt,Payload)
                SELECT json_extract(value,'$.Id'),json_extract(value,'$.LinkId'),json_extract(value,'$.OwnerId'),
                    json_extract(value,'$.TypeId'),json_extract(value,'$.Status'),json_extract(value,'$.ExpiresAt'),
                    json_extract(value,'$.Payload')
                FROM json_each({values}) WHERE 1
                ON CONFLICT(Id) DO UPDATE SET Status=excluded.Status,Payload=excluded.Payload
                """
            );
        }
    }

    private static void ProjectHypernetEscrow(WorldDbContext world, IReadOnlyList<EconomyChange<EconomyHypernetEscrow>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string deleted = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            world.Database.ExecuteSql($"DELETE FROM WorldHypernetEscrow WHERE ItemId IN (SELECT value FROM json_each({deleted}))");
            string values = JsonSerializer.Serialize(batch.Where(change => change.Value is not null).Select(change => change.Value));
            world.Database.ExecuteSql(
                $"""
                INSERT INTO WorldHypernetEscrow(ItemId,OfferId)
                SELECT json_extract(value,'$.ItemId'),json_extract(value,'$.OfferId') FROM json_each({values}) WHERE 1
                ON CONFLICT(ItemId) DO UPDATE SET OfferId=excluded.OfferId
                """
            );
        }
    }
}
