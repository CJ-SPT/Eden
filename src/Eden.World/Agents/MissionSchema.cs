using Eden.Data.World.Agents;
using Eden.Data.World.Characters;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Agents;

internal static class MissionSchema
{
    internal const int ResearchInvitationVersion = 243;

    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedResearchProject>().ToTable("WorldResearchProject").HasKey(p => p.Id);
        model.Entity<SavedResearchProject>().HasIndex(p => new { p.PilotId, p.AgentId }).IsUnique();
        model.Entity<SavedResearchProject>().HasOne<Pilot>().WithMany().HasForeignKey(p => p.PilotId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMission>().ToTable("WorldMission").HasKey(m => m.Id);
        model.Entity<SavedMission>().HasOne<Pilot>().WithMany().HasForeignKey(m => m.PilotId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMission>().HasIndex(m => new { m.PilotId, m.AgentId }).IsUnique().HasFilter("ClosedAt IS NULL");
        model.Entity<SavedMission>().HasIndex(m => new { m.SystemId, m.State });
        model.Entity<SavedMissionMember>().ToTable("WorldMissionMember").HasKey(m => m.NpcId);
        model
            .Entity<SavedMissionMember>()
            .HasOne<SavedMission>()
            .WithMany()
            .HasForeignKey(m => m.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMissionMember>().HasIndex(m => new { m.MissionId, m.Wave });
        model.Entity<SavedMissionStructure>().ToTable("WorldMissionStructure").HasKey(s => s.NpcId);
        model
            .Entity<SavedMissionStructure>()
            .HasOne<SavedMission>()
            .WithMany()
            .HasForeignKey(s => s.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMissionStructure>().HasIndex(s => new { s.MissionId, s.ObjectId }).IsUnique();
        model.Entity<SavedMissionRoom>().ToTable("WorldMissionRoom").HasKey(r => new { r.MissionId, r.RoomId });
        model.Entity<SavedMissionRoom>().HasOne<SavedMission>().WithMany().HasForeignKey(r => r.MissionId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMissionReinforcement>().ToTable("WorldMissionReinforcement").HasKey(r => new { r.MissionId, r.Wave });
        model
            .Entity<SavedMissionReinforcement>()
            .HasOne<SavedMission>()
            .WithMany()
            .HasForeignKey(r => r.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        model
            .Entity<SavedMissionGateUnlock>()
            .ToTable("WorldMissionGateUnlock")
            .HasKey(g => new
            {
                g.MissionId,
                g.GateObjectId,
                g.PilotId,
            });
        model
            .Entity<SavedMissionGateUnlock>()
            .HasOne<SavedMission>()
            .WithMany()
            .HasForeignKey(g => g.MissionId)
            .OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedMissionGateUnlock>().HasOne<Pilot>().WithMany().HasForeignKey(g => g.PilotId).OnDelete(DeleteBehavior.Cascade);
        model
            .Entity<SavedMissionProgress>()
            .ToTable("WorldMissionProgress")
            .HasKey(m => new
            {
                m.PilotId,
                m.FactionId,
                m.Level,
            });
        model.Entity<SavedMissionProgress>().HasOne<Pilot>().WithMany().HasForeignKey(m => m.PilotId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SavedAgentDecline>().ToTable("WorldAgentDecline").HasKey(m => new { m.PilotId, m.AgentId });
        model.Entity<SavedAgentDecline>().HasOne<Pilot>().WithMany().HasForeignKey(m => m.PilotId).OnDelete(DeleteBehavior.Cascade);
    }

    internal static void Upgrade(WorldDbContext world)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldResearchProject (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                AgentId INTEGER NOT NULL, SkillId INTEGER NOT NULL, Points REAL NOT NULL, PointsPerDay REAL NOT NULL,
                SettledAt INTEGER NOT NULL, InvitationDueAt INTEGER NOT NULL DEFAULT 1);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldResearchProject_PilotId_AgentId ON WorldResearchProject(PilotId,AgentId);
            CREATE TABLE IF NOT EXISTS WorldMission (
                Id INTEGER PRIMARY KEY AUTOINCREMENT, PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                AgentId INTEGER NOT NULL, MissionId INTEGER NOT NULL, Level INTEGER NOT NULL, State INTEGER NOT NULL,
                Storyline INTEGER NOT NULL, OfferedAt INTEGER NOT NULL, AcceptedAt INTEGER, ExpiresAt INTEGER NOT NULL,
                ClosedAt INTEGER, DestinationStation INTEGER NOT NULL, SystemId INTEGER NOT NULL,
                X REAL NOT NULL, Y REAL NOT NULL, Z REAL NOT NULL, Wave INTEGER NOT NULL, ObjectiveComplete INTEGER NOT NULL,
                IskCents INTEGER NOT NULL, LoyaltyPoints INTEGER NOT NULL, CorporationFraction REAL NOT NULL,
                FactionFraction REAL NOT NULL, PickupStation INTEGER);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldMission_PilotId_AgentId ON WorldMission(PilotId,AgentId) WHERE ClosedAt IS NULL;
            CREATE INDEX IF NOT EXISTS IX_WorldMission_SystemId_State ON WorldMission(SystemId,State);
            CREATE TABLE IF NOT EXISTS WorldMissionMember (
                NpcId INTEGER PRIMARY KEY, MissionId INTEGER NOT NULL REFERENCES WorldMission(Id) ON DELETE CASCADE,
                Wave INTEGER NOT NULL, Trigger INTEGER NOT NULL, CompletesMission INTEGER NOT NULL, Required INTEGER NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldMissionMember_MissionId_Wave ON WorldMissionMember(MissionId,Wave);
            CREATE TABLE IF NOT EXISTS WorldMissionStructure (
                NpcId INTEGER PRIMARY KEY, MissionId INTEGER NOT NULL REFERENCES WorldMission(Id) ON DELETE CASCADE,
                ObjectId INTEGER NOT NULL, Required INTEGER NOT NULL, CompletesMission INTEGER NOT NULL,
                DestroyedAt INTEGER, LootEmpty INTEGER NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldMissionStructure_MissionId_ObjectId
                ON WorldMissionStructure(MissionId,ObjectId);
            CREATE TABLE IF NOT EXISTS WorldMissionRoom (
                MissionId INTEGER NOT NULL REFERENCES WorldMission(Id) ON DELETE CASCADE,
                RoomId INTEGER NOT NULL, Wave INTEGER NOT NULL, PRIMARY KEY(MissionId,RoomId));
            CREATE TABLE IF NOT EXISTS WorldMissionReinforcement (
                MissionId INTEGER NOT NULL REFERENCES WorldMission(Id) ON DELETE CASCADE,
                Wave INTEGER NOT NULL, SystemId INTEGER NOT NULL, DueAt INTEGER NOT NULL,
                PRIMARY KEY(MissionId,Wave));
            CREATE TABLE IF NOT EXISTS WorldMissionGateUnlock (
                MissionId INTEGER NOT NULL REFERENCES WorldMission(Id) ON DELETE CASCADE,
                GateObjectId INTEGER NOT NULL, PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                ResetAt INTEGER NOT NULL, PRIMARY KEY(MissionId,GateObjectId,PilotId));
            CREATE TABLE IF NOT EXISTS WorldMissionProgress (
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE, FactionId INTEGER NOT NULL,
                Level INTEGER NOT NULL, Completed INTEGER NOT NULL, PRIMARY KEY(PilotId,FactionId,Level));
            CREATE TABLE IF NOT EXISTS WorldAgentDecline (
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE, AgentId INTEGER NOT NULL,
                LastFreeDeclineAt INTEGER NOT NULL, PRIMARY KEY(PilotId,AgentId));
            """
        );
        var researchColumns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldResearchProject')");
        if (!researchColumns.AsEnumerable().Contains("InvitationDueAt"))
        {
            // A deadline of 1 lets the scheduler reconcile each existing project with its last mission.
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldResearchProject ADD COLUMN InvitationDueAt INTEGER NOT NULL DEFAULT 1");
        }
        var columns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldMissionMember')").ToHashSet();
        if (!columns.Contains("LootTypeId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMissionMember ADD COLUMN LootTypeId INTEGER NOT NULL DEFAULT 0");
        }
        if (!columns.Contains("LootQuantity"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMissionMember ADD COLUMN LootQuantity INTEGER NOT NULL DEFAULT 0");
        }
        var missionColumns = world.Database.SqlQueryRaw<string>("SELECT name AS Value FROM pragma_table_info('WorldMission')").ToHashSet();
        if (!missionColumns.Contains("PickupStation"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMission ADD COLUMN PickupStation INTEGER");
        }
        if (!missionColumns.Contains("BonusIskCents"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMission ADD COLUMN BonusIskCents INTEGER NOT NULL DEFAULT 0");
        }
        if (!missionColumns.Contains("BonusWindowTicks"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMission ADD COLUMN BonusWindowTicks INTEGER NOT NULL DEFAULT 0");
        }
        if (!missionColumns.Contains("ItemRewardTypeId"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMission ADD COLUMN ItemRewardTypeId INTEGER NOT NULL DEFAULT 0");
        }
        if (!missionColumns.Contains("ItemRewardQuantity"))
        {
            world.Database.ExecuteSqlRaw("ALTER TABLE WorldMission ADD COLUMN ItemRewardQuantity INTEGER NOT NULL DEFAULT 0");
        }
    }
}
