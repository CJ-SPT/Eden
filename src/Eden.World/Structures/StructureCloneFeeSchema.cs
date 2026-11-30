using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StructureCloneFeeSchema
{
    internal const int Version = 252;

    internal static void Configure(ModelBuilder model)
    {
        var fees = model.Entity<SavedStructureCloneFee>();
        fees.ToTable(
            "WorldStructureCloneFee",
            table =>
            {
                table.HasCheckConstraint("CK_StructureCloneFee_Group", "GroupId >= 0");
                table.HasCheckConstraint("CK_StructureCloneFee_Isk", "Isk BETWEEN 0 AND 100000000");
            }
        );
        fees.HasKey(row => new { row.CorporationId, row.GroupId });
        fees.HasOne<SavedCorporation>().WithMany().HasForeignKey(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStructureCloneFee(
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                GroupId INTEGER NOT NULL CONSTRAINT CK_StructureCloneFee_Group CHECK(GroupId >= 0),
                Isk INTEGER NOT NULL CONSTRAINT CK_StructureCloneFee_Isk CHECK(Isk BETWEEN 0 AND 100000000),
                PRIMARY KEY(CorporationId, GroupId));
            """
        );
}
