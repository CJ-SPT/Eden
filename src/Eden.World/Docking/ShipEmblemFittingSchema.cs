using Eden.Data.World.Characters;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Docking;

internal static class ShipEmblemFittingSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var row = model.Entity<SavedShipEmblemFit>();
        row.ToTable("WorldShipEmblemFit").HasKey(fit => new { fit.ShipId, fit.BackendSlot });
        row.HasOne<Ship>().WithMany().HasForeignKey(fit => fit.ShipId);
        row.HasOne<Pilot>().WithMany().HasForeignKey(fit => fit.PilotId);
        row.HasIndex(fit => fit.PilotId);
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldShipEmblemFit(
                ShipId INTEGER NOT NULL REFERENCES WorldShip(Id) ON DELETE CASCADE,
                BackendSlot INTEGER NOT NULL, PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                Kind INTEGER NOT NULL, PRIMARY KEY(ShipId,BackendSlot));
            CREATE INDEX IF NOT EXISTS IX_WorldShipEmblemFit_PilotId ON WorldShipEmblemFit(PilotId);
            """
        );
}
