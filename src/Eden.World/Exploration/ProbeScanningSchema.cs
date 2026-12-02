using Eden.Data.World.Exploration;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class ProbeScanningSchema
{
    internal const int ActivityVersion = 250;
    internal const int TransitVersion = 269;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedScanProbe>().ToTable("WorldScanProbe").HasKey(p => p.Id);
        model.Entity<SavedScanProbe>().HasIndex(p => new { p.PilotId, p.SystemId });
        model.Entity<SavedScanProbe>().HasIndex(p => p.SystemId);
        model.Entity<SavedScanProbe>().Property(p => p.Inactive).HasDefaultValue(false);
        model.Entity<SavedProbeScan>().ToTable("WorldProbeScan").HasKey(p => p.PilotId);
        model.Entity<SavedResolvedSignature>().ToTable("WorldResolvedSignature").HasKey(p => new { p.PilotId, p.SiteId });
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldScanProbe (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL, SystemId INTEGER NOT NULL,
                TypeId INTEGER NOT NULL, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL,
                ExpiresAt INTEGER NOT NULL, ProfileJson TEXT NOT NULL, Inactive INTEGER NOT NULL DEFAULT 0,
                TransitJson TEXT, ReturnAt INTEGER);
            CREATE INDEX IF NOT EXISTS IX_WorldScanProbe_PilotId_SystemId ON WorldScanProbe(PilotId,SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldScanProbe_SystemId ON WorldScanProbe(SystemId);
            CREATE TABLE IF NOT EXISTS WorldProbeScan (
                PilotId INTEGER PRIMARY KEY, StartedAt INTEGER NOT NULL, ReadyAt INTEGER NOT NULL, ScanJson TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS WorldResolvedSignature (
                PilotId INTEGER NOT NULL, SiteId INTEGER NOT NULL, SystemId INTEGER NOT NULL, PRIMARY KEY(PilotId,SiteId));
            """
        );

    internal static void UpgradeActivity(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldScanProbe')").ToArray();
        if (!columns.Contains(nameof(SavedScanProbe.Inactive)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldScanProbe ADD COLUMN Inactive INTEGER NOT NULL DEFAULT 0");
        }
    }

    internal static void UpgradeTransit(WorldDbContext world)
    {
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldScanProbe')").ToArray();
        if (!columns.Contains(nameof(SavedScanProbe.TransitJson)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldScanProbe ADD COLUMN TransitJson TEXT");
        }
        if (!columns.Contains(nameof(SavedScanProbe.ReturnAt)))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldScanProbe ADD COLUMN ReturnAt INTEGER");
        }
    }
}
