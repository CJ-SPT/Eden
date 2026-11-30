using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StructureOfficeFeeSchema
{
    internal const int Version = 254;

    internal static void Configure(ModelBuilder model)
    {
        var fees = model.Entity<SavedStructureOfficeFee>();
        fees.ToTable(
            "WorldStructureOfficeFee",
            table =>
            {
                table.HasCheckConstraint("CK_StructureOfficeFee_Group", "GroupId >= 0");
                table.HasCheckConstraint("CK_StructureOfficeFee_Isk", "Isk BETWEEN 0 AND 1000000000");
            }
        );
        fees.HasKey(row => new { row.CorporationId, row.GroupId });
        fees.HasOne<SavedCorporation>().WithMany().HasForeignKey(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStructureOfficeFee(
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                GroupId INTEGER NOT NULL CONSTRAINT CK_StructureOfficeFee_Group CHECK(GroupId >= 0),
                Isk INTEGER NOT NULL CONSTRAINT CK_StructureOfficeFee_Isk CHECK(Isk BETWEEN 0 AND 1000000000),
                PRIMARY KEY(CorporationId, GroupId));
            """
        );
}
