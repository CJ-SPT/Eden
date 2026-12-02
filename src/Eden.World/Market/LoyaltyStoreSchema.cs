using Eden.Data.World.Characters;
using Eden.Data.World.Market;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Market;

internal static class LoyaltyStoreSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var wallet = model.Entity<SavedAnalysisKreditWallet>();
        wallet.ToTable("WorldAnalysisKreditWallet").HasKey(row => row.PilotId);
        wallet.HasOne<Pilot>().WithOne().HasForeignKey<SavedAnalysisKreditWallet>(row => row.PilotId);
        var license = model.Entity<SavedShipEmblemLicense>();
        license.ToTable("WorldShipEmblemLicense").HasKey(row => new { row.PilotId, row.LicenseTypeId });
        license.HasOne<Pilot>().WithMany().HasForeignKey(row => row.PilotId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldAnalysisKreditWallet(
                PilotId INTEGER PRIMARY KEY REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                Balance INTEGER NOT NULL CHECK(Balance >= 0));
            CREATE TABLE IF NOT EXISTS WorldShipEmblemLicense(
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                LicenseTypeId INTEGER NOT NULL,
                HullTypeId INTEGER NOT NULL,
                Kind INTEGER NOT NULL,
                PRIMARY KEY(PilotId,LicenseTypeId));
            """
        );
}
