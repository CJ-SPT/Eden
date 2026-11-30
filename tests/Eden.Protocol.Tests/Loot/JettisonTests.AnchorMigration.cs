using Eden.Data.World.Inventory;
using Eden.Gameplay.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Loot;

public sealed partial class JettisonTests
{
    [Fact]
    public void Version248DeployedCargoContainerKeepsItsExpiryWhenAnchoringColumnsAreAdded()
    {
        using var db = NewWorld();
        LoadReusableContainers(db.Services.GetRequiredService<WorldDatabase>());
        var pilot = db.Store.FindPilot(AccountId)!;
        long id = Seed(db, pilot.ShipId, InventoryFlag.Cargo, 1, SecureCanType);
        long expiry = Now + TimeSpan.TicksPerHour;
        using (WorldDbContext legacy = new(db.Path))
        {
            legacy.Database.ExecuteSqlRaw(
                """
                ALTER TABLE WorldDeployedCargoContainer DROP COLUMN AnchorState;
                ALTER TABLE WorldDeployedCargoContainer DROP COLUMN AnchorStartedAt;
                ALTER TABLE WorldDeployedCargoContainer DROP COLUMN AnchorCompletesAt;
                PRAGMA user_version=248;
                """
            );
            legacy.Database.ExecuteSql(
                $"UPDATE WorldItem SET Singleton=1, LocationId={SystemId}, FlagId={(int)InventoryFlag.None} WHERE Id={id}"
            );
            legacy.Database.ExecuteSql(
                $"""
                INSERT INTO WorldDeployedCargoContainer(ItemId,SystemId,X,Y,Z,CorporationId,ExpiresAt,Abandoned)
                VALUES ({id},{SystemId},100,200,300,1,{expiry},1)
                """
            );
        }

        _ = WorldInitialization.Open(db.Path);
        AssertMigrated();
        using (WorldDbContext interrupted = new(db.Path))
        {
            // The schema transaction may commit before the final version is recorded.
            interrupted.Database.ExecuteSqlRaw("PRAGMA user_version=248");
        }
        _ = WorldInitialization.Open(db.Path);
        AssertMigrated();

        void AssertMigrated()
        {
            using WorldDbContext migrated = new(db.Path);
            Assert.Equal(WorldMigration.CurrentVersion, migrated.Database.SqlQueryRaw<int>("PRAGMA user_version").AsEnumerable().Single());
            var deployed = Assert.Single(migrated.Set<SavedDeployedCargoContainer>());
            Assert.Equal((id, SystemId, expiry, true), (deployed.ItemId, deployed.SystemId, deployed.ExpiresAt!.Value, deployed.Abandoned));
            Assert.Equal(CargoContainerAnchorState.Unanchored, deployed.AnchorState);
            Assert.Null(deployed.AnchorStartedAt);
            Assert.Null(deployed.AnchorCompletesAt);
            var item = migrated.Set<OwnedItem>().Find(id)!;
            Assert.True(item.Singleton);
            Assert.Equal(SystemId, item.LocationId);
        }
    }
}
