using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Structures;

internal static class StructureIndustryFeeSchema
{
    internal const int Version = 272;
    private const string AllowedKinds = "Kind IN (3,26,27,28,29,30,31,32,33)";
    private const string AllowedRate = "BasisPoints BETWEEN 0 AND CASE Kind WHEN 3 THEN 5000 ELSE 1000 END";

    internal static void Configure(ModelBuilder model)
    {
        var fees = model.Entity<SavedStructureIndustryFee>();
        fees.ToTable(
            "WorldStructureIndustryFee",
            table =>
            {
                table.HasCheckConstraint("CK_StructureIndustryFee_Group", "GroupId >= 0");
                table.HasCheckConstraint("CK_StructureIndustryFee_Kind", AllowedKinds);
                table.HasCheckConstraint("CK_StructureIndustryFee_Rate", AllowedRate);
            }
        );
        fees.HasKey(row => new
        {
            row.CorporationId,
            row.GroupId,
            row.Kind,
        });
        fees.HasOne<SavedCorporation>().WithMany().HasForeignKey(row => row.CorporationId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            $$"""
            CREATE TABLE IF NOT EXISTS WorldStructureIndustryFee(
                CorporationId INTEGER NOT NULL REFERENCES WorldCorporation(Id) ON DELETE CASCADE,
                GroupId INTEGER NOT NULL CONSTRAINT CK_StructureIndustryFee_Group CHECK(GroupId >= 0),
                Kind INTEGER NOT NULL CONSTRAINT CK_StructureIndustryFee_Kind CHECK({{AllowedKinds}}),
                BasisPoints INTEGER NOT NULL CONSTRAINT CK_StructureIndustryFee_Rate CHECK({{AllowedRate}}),
                PRIMARY KEY(CorporationId, GroupId, Kind));
            """
        );
}
