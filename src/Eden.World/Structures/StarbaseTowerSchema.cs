using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StarbaseTowerSchema
{
    internal const int FuelVersion = 299;

    internal static void Configure(ModelBuilder model)
    {
        var tower = model.Entity<SavedStarbaseTower>();
        tower.ToTable("WorldStarbaseTower").HasKey(row => row.Id);
        tower.HasIndex(row => row.SystemId);
        tower.HasIndex(row => row.CorporationId);
        var field = model.Entity<SavedStarbaseForceField>();
        field.ToTable("WorldStarbaseForceField").HasKey(row => row.TowerId);
        field.Property(row => row.TowerId).ValueGeneratedNever();
        var permissions = model.Entity<SavedStarbasePermissions>();
        permissions.ToTable("WorldStarbasePermissions").HasKey(row => row.TowerId);
        permissions.Property(row => row.TowerId).ValueGeneratedNever();
        var sentries = model.Entity<SavedStarbaseSentrySettings>();
        sentries.ToTable("WorldStarbaseSentrySettings").HasKey(row => row.TowerId);
        sentries.Property(row => row.TowerId).ValueGeneratedNever();
    }

    internal static void Upgrade(WorldDbContext world)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseTower (
                Id INTEGER PRIMARY KEY, TypeId INTEGER NOT NULL, CorporationId INTEGER NOT NULL, SystemId INTEGER NOT NULL,
                MoonId INTEGER, X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, State INTEGER NOT NULL, StartedAt INTEGER, EndsAt INTEGER
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseTower_SystemId ON WorldStarbaseTower(SystemId);
            CREATE INDEX IF NOT EXISTS IX_WorldStarbaseTower_CorporationId ON WorldStarbaseTower(CorporationId);
            """
        );
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldStarbaseTower')").ToHashSet();
        if (!columns.Contains("NextFuelAt"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldStarbaseTower ADD COLUMN NextFuelAt INTEGER");
        }
        if (!columns.Contains("ShowFuelInCalendar"))
        {
            world.Database.ExecuteSqlRaw(
                """
                ALTER TABLE WorldStarbaseTower ADD COLUMN ShowFuelInCalendar INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE WorldStarbaseTower ADD COLUMN SendFuelNotifications INTEGER NOT NULL DEFAULT 0;
                ALTER TABLE WorldStarbaseTower ADD COLUMN FuelCalendarEventId INTEGER;
                ALTER TABLE WorldStarbaseTower ADD COLUMN FuelAlertSent INTEGER NOT NULL DEFAULT 0;
                """
            );
        }
        world.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_WorldStarbaseTower_NextFuelAt ON WorldStarbaseTower(NextFuelAt)");
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStarbaseForceField (
                TowerId INTEGER PRIMARY KEY, BallId INTEGER NOT NULL,
                AllowCorporation INTEGER NOT NULL, AllowAlliance INTEGER NOT NULL,
                PasswordSalt TEXT NOT NULL, PasswordVerifier TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS WorldStarbasePermissions (
                TowerId INTEGER PRIMARY KEY, Anchor INTEGER NOT NULL, Unanchor INTEGER NOT NULL,
                Online INTEGER NOT NULL, Offline INTEGER NOT NULL, ReadOrDeposit INTEGER NOT NULL, Withdraw INTEGER NOT NULL
            );
            CREATE TABLE IF NOT EXISTS WorldStarbaseSentrySettings (
                TowerId INTEGER PRIMARY KEY, StandingBelow REAL, SecurityBelow REAL,
                AttackStatusDrop INTEGER NOT NULL, AttackWarTargets INTEGER NOT NULL, UseAllianceStandings INTEGER NOT NULL
            );
            """
        );
    }

    internal static void BackfillFuelAuthorityHistory(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            INSERT INTO WorldAllianceHistory (CorporationId, AllianceId, StartedAt)
            SELECT member.CorporationId, member.AllianceId, member.JoinedAt FROM WorldAllianceMember member
            WHERE member.JoinedAt > 0 AND NOT EXISTS (
                SELECT 1 FROM WorldAllianceHistory history WHERE history.CorporationId = member.CorporationId
            );
            INSERT INTO WorldSovereigntyOwnershipChange (SystemId, OwnerId, ChangedAt)
            SELECT claim.SystemId, claim.AllianceId, claim.ClaimedAt FROM WorldSovereigntyClaim claim
            WHERE claim.AllianceId > 0 AND claim.ClaimedAt > 0 AND NOT EXISTS (
                SELECT 1 FROM WorldSovereigntyOwnershipChange history WHERE history.SystemId = claim.SystemId
            );
            """
        );
}
