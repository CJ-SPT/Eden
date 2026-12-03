using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Repair;

internal static class RemoteRepairSchema
{
    internal static void Upgrade(WorldDbContext world)
    {
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldRemoteRepair(
                ModuleId INTEGER PRIMARY KEY REFERENCES WorldItem(Id) ON DELETE CASCADE,
                PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                SourceShipId INTEGER NOT NULL REFERENCES WorldShip(Id) ON DELETE CASCADE,
                TargetId INTEGER NOT NULL,
                SystemId INTEGER NOT NULL, CycleJson TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS IX_WorldRemoteRepair_TargetId ON WorldRemoteRepair(TargetId);
            """
        );
        if (
            world
                .Database.SqlQueryRaw<int>(
                    "SELECT COUNT(*) AS Value FROM pragma_foreign_key_list('WorldRemoteRepair') WHERE [from]='TargetId'"
                )
                .Single() != 0
        )
        {
            world.Database.ExecuteSqlRaw(
                """
                CREATE TABLE WorldRemoteRepairNew(
                    ModuleId INTEGER PRIMARY KEY REFERENCES WorldItem(Id) ON DELETE CASCADE,
                    PilotId INTEGER NOT NULL REFERENCES WorldPilot(Id) ON DELETE CASCADE,
                    SourceShipId INTEGER NOT NULL REFERENCES WorldShip(Id) ON DELETE CASCADE,
                    TargetId INTEGER NOT NULL, SystemId INTEGER NOT NULL, CycleJson TEXT NOT NULL);
                INSERT INTO WorldRemoteRepairNew(ModuleId,PilotId,SourceShipId,TargetId,SystemId,CycleJson)
                    SELECT ModuleId,PilotId,SourceShipId,TargetId,SystemId,CycleJson FROM WorldRemoteRepair;
                DROP TABLE WorldRemoteRepair;
                ALTER TABLE WorldRemoteRepairNew RENAME TO WorldRemoteRepair;
                CREATE INDEX IX_WorldRemoteRepair_TargetId ON WorldRemoteRepair(TargetId);
                """
            );
        }
        world.Database.ExecuteSqlRaw(
            """
            CREATE TRIGGER IF NOT EXISTS TR_WorldRemoteRepair_TargetShip_Delete AFTER DELETE ON WorldShip
            BEGIN DELETE FROM WorldRemoteRepair WHERE TargetId=OLD.Id; END;
            """
        );
    }
}
