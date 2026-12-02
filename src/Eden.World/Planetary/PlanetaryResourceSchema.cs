using Eden.Data.World.Planetary;
using Eden.Gameplay.Planetary;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Planetary;

internal static class PlanetaryResourceSchema
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<SavedPlanetaryResources>().ToTable("WorldPlanetaryResources").HasKey(row => row.PlanetId);
        model.Entity<SavedPlanetaryResources>().Property(row => row.PlanetId).ValueGeneratedNever();
    }

    internal static void Upgrade(WorldDbContext world, long now)
    {
        const string table = "WorldPlanetaryResources";
        if (
            world
                .Database.SqlQuery<int>($"SELECT EXISTS(SELECT 1 FROM sqlite_master WHERE type='table' AND name={table}) AS Value")
                .Single() != 0
        )
        {
            return;
        }
        world.Database.ExecuteSqlRaw("CREATE TABLE WorldPlanetaryResources(PlanetId INTEGER PRIMARY KEY, StateJson TEXT NOT NULL);");
        long cutoff = now - PlanetaryResources.RecoveryWindow;
        world.Database.ExecuteSql(
            $"""
            WITH programs AS (
                SELECT colony.PlanetId, pin.value ->> '$.Id' AS PinId, pin.value -> '$.Program' AS Program,
                       pin.value -> '$.Heads' AS Heads
                FROM WorldPlanetaryColony AS colony
                JOIN json_each(CASE WHEN json_valid(colony.StateJson) THEN colony.StateJson END, '$.Pins') AS pin
                WHERE pin.value ->> '$.Program.ExpiresAt' > {cutoff} AND json_array_length(pin.value -> '$.Heads') > 0
                ORDER BY colony.PlanetId, pin.value ->> '$.Program.InstalledAt', PinId
            )
            INSERT INTO WorldPlanetaryResources(PlanetId,StateJson)
            SELECT PlanetId,json_group_array(json_object(
                'PinId',PinId,'TypeId',Program ->> '$.TypeId',
                'InstalledAt',Program ->> '$.InstalledAt','EndsAt',Program ->> '$.ExpiresAt',
                'DurationTicks',(Program ->> '$.ExpiresAt') - (Program ->> '$.InstalledAt'),
                'CycleTicks',Program ->> '$.CycleTicks','HeadRadius',Program ->> '$.HeadRadius','Heads',json(Heads)
            ))
            FROM programs GROUP BY PlanetId
            """
        );
    }
}
