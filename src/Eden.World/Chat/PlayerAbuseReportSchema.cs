using Eden.Data.World.Chat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Chat;

internal static class PlayerAbuseReportSchema
{
    internal const string Table = "WorldPlayerAbuseReport";

    internal static void Configure(ModelBuilder model)
    {
        var reports = model.Entity<SavedPlayerAbuseReport>().ToTable(Table);
        reports.HasKey(row => row.Id);
        reports.HasIndex(row => row.ReporterAccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldPlayerAbuseReport(
                Id INTEGER PRIMARY KEY AUTOINCREMENT, ReporterAccountId INTEGER NOT NULL,
                ReporterPilotId INTEGER NOT NULL, TargetPilotId INTEGER NOT NULL, Kind INTEGER NOT NULL,
                SubmittedAt INTEGER NOT NULL, Comments TEXT NOT NULL, ChatChannel TEXT, ChatTime TEXT, ChatContent TEXT);
            CREATE INDEX IF NOT EXISTS IX_WorldPlayerAbuseReport_ReporterAccountId ON WorldPlayerAbuseReport(ReporterAccountId);
            """
        );
}
