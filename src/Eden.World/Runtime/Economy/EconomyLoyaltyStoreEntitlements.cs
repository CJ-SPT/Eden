using System.Text.Json;
using Eden.Data.World.Market;
using Eden.Gameplay.Market;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed partial class ResidentEconomy
{
    private sealed record AnalysisWallet(long PilotId, long Balance);

    private sealed record EmblemLicense(long PilotId, int LicenseTypeId, int HullTypeId, ShipEmblemKind Kind);

    private void RegisterLoyaltyStoreEntitlements()
    {
        Register(
            new EconomyTable<SavedAnalysisKreditWallet, AnalysisWallet>(
                "WorldAnalysisKreditWallet",
                row => new(row.PilotId),
                row => new(row.PilotId, row.Balance),
                state => new() { PilotId = state.PilotId, Balance = state.Balance },
                ProjectAnalysisWallets,
                "PilotId,Balance",
                reader => new(reader.GetInt64(1), reader.GetInt64(2)),
                state => new(state.PilotId),
                primaryColumn: "PilotId",
                rowIdIsKey: true
            )
        );
        Register(
            new EconomyTable<SavedShipEmblemLicense, EmblemLicense>(
                "WorldShipEmblemLicense",
                row => new(row.PilotId, row.LicenseTypeId),
                row => new(row.PilotId, row.LicenseTypeId, row.HullTypeId, row.Kind),
                state =>
                    new()
                    {
                        PilotId = state.PilotId,
                        LicenseTypeId = state.LicenseTypeId,
                        HullTypeId = state.HullTypeId,
                        Kind = state.Kind,
                    },
                ProjectEmblems,
                "PilotId,LicenseTypeId,HullTypeId,Kind",
                reader => new(reader.GetInt64(1), reader.GetInt32(2), reader.GetInt32(3), (ShipEmblemKind)reader.GetInt32(4)),
                state => new(state.PilotId, state.LicenseTypeId),
                indexes: [new(nameof(SavedShipEmblemLicense.PilotId), state => state.PilotId)],
                primaryColumn: null
            )
        );
    }

    private static void ProjectAnalysisWallets(WorldDbContext world, IReadOnlyList<EconomyChange<AnalysisWallet>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key.Id));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<AnalysisWallet>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldAnalysisKreditWallet WHERE PilotId IN (SELECT value FROM json_each({removed}));
                INSERT INTO WorldAnalysisKreditWallet(PilotId,Balance)
                SELECT json_extract(value,'$.PilotId'),json_extract(value,'$.Balance') FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId) DO UPDATE SET Balance=excluded.Balance;
                """
            );
        }
    }

    private static void ProjectEmblems(WorldDbContext world, IReadOnlyList<EconomyChange<EmblemLicense>> changes)
    {
        foreach (var batch in changes.Chunk(ProjectionBatchSize))
        {
            string removed = JsonSerializer.Serialize(batch.Where(change => change.Value is null).Select(change => change.Key));
            string rows = JsonSerializer.Serialize(batch.Select(change => change.Value).OfType<EmblemLicense>());
            world.Database.ExecuteSql(
                $"""
                DELETE FROM WorldShipEmblemLicense WHERE EXISTS (
                    SELECT 1 FROM json_each({removed})
                    WHERE PilotId=json_extract(value,'$.Id') AND LicenseTypeId=json_extract(value,'$.Part'));
                INSERT INTO WorldShipEmblemLicense(PilotId,LicenseTypeId,HullTypeId,Kind)
                SELECT json_extract(value,'$.PilotId'),json_extract(value,'$.LicenseTypeId'),
                    json_extract(value,'$.HullTypeId'),json_extract(value,'$.Kind') FROM json_each({rows}) WHERE 1
                ON CONFLICT(PilotId,LicenseTypeId) DO UPDATE SET HullTypeId=excluded.HullTypeId,Kind=excluded.Kind;
                """
            );
        }
    }
}
