using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StructureAccessProfileSchema
{
    internal const int Version = 277;

    internal static void Configure(ModelBuilder model)
    {
        var profiles = model.Entity<SavedStructureAccessProfile>().ToTable("WorldStructureAccessProfile");
        profiles.HasKey(row => row.Id);
        profiles.HasIndex(row => row.CorporationId);
        var assignments = model.Entity<SavedStructureProfileAssignment>().ToTable("WorldStructureProfileAssignment");
        assignments.HasKey(row => row.StructureId);
        assignments.HasIndex(row => row.ProfileId);
        model
            .Entity<SavedStructureProfileRule>()
            .ToTable("WorldStructureProfileRule")
            .HasKey(row => new
            {
                row.ProfileId,
                row.GroupId,
                row.Setting,
            });
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStructureAccessProfile (
            Id INTEGER PRIMARY KEY, CorporationId INTEGER NOT NULL, Name TEXT NOT NULL,
            Description TEXT NOT NULL, IsDefault INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStructureAccessProfile_CorporationId ON WorldStructureAccessProfile(CorporationId);
            CREATE TABLE IF NOT EXISTS WorldStructureProfileAssignment (
                StructureId INTEGER PRIMARY KEY, ProfileId INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_WorldStructureProfileAssignment_ProfileId ON WorldStructureProfileAssignment(ProfileId);
            CREATE TABLE IF NOT EXISTS WorldStructureProfileRule (
                ProfileId INTEGER NOT NULL, GroupId INTEGER NOT NULL, Setting INTEGER NOT NULL, Value INTEGER NOT NULL,
                PRIMARY KEY (ProfileId, GroupId, Setting)
            );
            """
        );
}
