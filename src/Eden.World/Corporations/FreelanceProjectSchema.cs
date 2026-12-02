using Eden.Data.World.Corporations;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Corporations;

internal static class FreelanceProjectSchema
{
    internal const string Projects = "WorldFreelanceProject";
    internal const string Participants = "WorldFreelanceParticipation";
    internal const string Deliveries = "WorldFreelanceDelivery";

    internal static void Configure(ModelBuilder model)
    {
        var projects = model.Entity<SavedFreelanceProject>();
        projects.ToTable(Projects).HasKey(row => row.Id);
        projects.Property(row => row.Id).ValueGeneratedNever();
        projects.HasIndex(row => row.Token).IsUnique();
        projects.HasIndex(row => row.CorporationId);
        projects.HasIndex(row => row.Deadline);

        var participants = model.Entity<SavedFreelanceParticipation>();
        participants.ToTable(Participants).HasKey(row => row.Id);
        participants.Property(row => row.Id).ValueGeneratedNever();
        participants.HasIndex(row => new { row.ProjectId, row.PilotId }).IsUnique();
        participants.HasIndex(row => row.PilotId);
        participants.HasIndex(row => row.ContributionPilotId);

        var deliveries = model.Entity<SavedFreelanceDelivery>();
        deliveries.ToTable(Deliveries).HasKey(row => row.Id);
        deliveries.Property(row => row.Id).ValueGeneratedNever();
        deliveries.HasIndex(row => row.Token).IsUnique();
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldFreelanceProject(
                Id INTEGER PRIMARY KEY, CorporationId INTEGER NOT NULL, Token TEXT NOT NULL, Deadline INTEGER,
                Kind INTEGER NOT NULL, DataJson TEXT NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldFreelanceProject_Token ON WorldFreelanceProject(Token);
            CREATE INDEX IF NOT EXISTS IX_WorldFreelanceProject_CorporationId ON WorldFreelanceProject(CorporationId);
            CREATE INDEX IF NOT EXISTS IX_WorldFreelanceProject_Deadline ON WorldFreelanceProject(Deadline);
            CREATE TABLE IF NOT EXISTS WorldFreelanceParticipation(
                Id INTEGER PRIMARY KEY, ProjectId INTEGER NOT NULL, PilotId INTEGER NOT NULL,
                ContributionPilotId INTEGER NOT NULL, State INTEGER NOT NULL,
                Progress INTEGER NOT NULL, Redeemed INTEGER NOT NULL, FractionalProgress TEXT NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldFreelanceParticipation_ProjectId_PilotId
                ON WorldFreelanceParticipation(ProjectId,PilotId);
            CREATE INDEX IF NOT EXISTS IX_WorldFreelanceParticipation_PilotId ON WorldFreelanceParticipation(PilotId);
            CREATE INDEX IF NOT EXISTS IX_WorldFreelanceParticipation_ContributionPilotId
                ON WorldFreelanceParticipation(ContributionPilotId);
            CREATE TABLE IF NOT EXISTS WorldFreelanceDelivery(
                Id INTEGER PRIMARY KEY, PilotId INTEGER NOT NULL, Token TEXT NOT NULL, Quantity INTEGER NOT NULL);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldFreelanceDelivery_Token ON WorldFreelanceDelivery(Token);
            """
        );
}
