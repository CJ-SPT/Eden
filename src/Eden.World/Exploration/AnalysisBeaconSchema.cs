using Eden.Data.World.Flight;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Exploration;

internal static class AnalysisBeaconSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var links = model.Entity<SavedRogueAnalysis>();
        links.ToTable("WorldRogueAnalysis").HasKey(row => row.BeaconId);
        links.Property(row => row.BeaconId).ValueGeneratedNever();
        links.HasIndex(row => row.SystemId);
        links.HasIndex(row => row.ShipId);
        links.HasIndex(row => row.RewardContainerId);
        model.Entity<SavedAnalysisResource>().ToTable("WorldAnalysisResource").HasKey(row => new { row.OwnerId, row.Kind });
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldRogueAnalysis (
                BeaconId INTEGER PRIMARY KEY, SystemId INTEGER NOT NULL, PilotId INTEGER NOT NULL, ShipId INTEGER NOT NULL,
                LinkEndsAt INTEGER NOT NULL, RestrictionsEndAt INTEGER NOT NULL, DroneId INTEGER, ScanStartedAt INTEGER,
                RewardClosesAt INTEGER, RewardContainerId INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_WorldRogueAnalysis_SystemId ON WorldRogueAnalysis(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldRogueAnalysis_ShipId ON WorldRogueAnalysis(ShipId);
            CREATE INDEX IF NOT EXISTS IX_WorldRogueAnalysis_RewardContainerId ON WorldRogueAnalysis(RewardContainerId);
            CREATE TABLE IF NOT EXISTS WorldAnalysisResource (
                OwnerId INTEGER NOT NULL, Kind INTEGER NOT NULL, Level REAL NOT NULL, UpdatedAt INTEGER NOT NULL,
                PRIMARY KEY(OwnerId,Kind)
            );
            """
        );
}
