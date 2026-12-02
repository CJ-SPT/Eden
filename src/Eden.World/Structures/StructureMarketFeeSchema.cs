using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StructureMarketFeeSchema
{
    internal const int Version = 268;

    internal static void Configure(ModelBuilder model)
    {
        var fees = model.Entity<SavedStructureMarketFee>();
        fees.ToTable(
            "WorldStructureMarketFee",
            table =>
            {
                table.HasCheckConstraint("CK_StructureMarketFee_Group", "GroupId >= 0");
                table.HasCheckConstraint("CK_StructureMarketFee_BasisPoints", "BasisPoints BETWEEN 0 AND 1150");
            }
        );
        fees.HasKey(row => new { row.CorporationId, row.GroupId });
        fees.HasOne<SavedCorporation>().WithMany().HasForeignKey(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldStructureMarketFee(
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                GroupId INTEGER NOT NULL CONSTRAINT CK_StructureMarketFee_Group CHECK(GroupId >= 0),
                BasisPoints INTEGER NOT NULL CONSTRAINT CK_StructureMarketFee_BasisPoints CHECK(BasisPoints BETWEEN 0 AND 1150),
                PRIMARY KEY(CorporationId, GroupId));
            """
        );
}
