using Eden.Data.World.Support;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Support;

internal static class PetitionSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var petition = model.Entity<SavedSupportPetition>();
        petition.ToTable("WorldSupportPetition").HasKey(row => row.Id);
        petition.HasIndex(row => row.OwnerAccountId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldSupportPetition(
                Id INTEGER PRIMARY KEY, OwnerAccountId INTEGER NOT NULL, PetitionerId INTEGER NOT NULL,
                AssigneeId INTEGER, Queue INTEGER NOT NULL, Status INTEGER NOT NULL, CreatedAt INTEGER NOT NULL,
                ModifiedAt INTEGER NOT NULL, Content TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldSupportPetition_OwnerAccountId ON WorldSupportPetition(OwnerAccountId);
            """
        );
}
