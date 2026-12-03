using System.Text.Json;
using Eden.Data.World.Mining;
using Eden.Gameplay.Mining;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Mining;

internal static class NpcMiningFleetSchema
{
    internal static void Configure(ModelBuilder model)
    {
        var fleet = model.Entity<SavedNpcMiningFleet>();
        fleet.ToTable("WorldNpcMiningFleet").HasKey(row => row.EncounterId);
        fleet.Property(row => row.EncounterId).ValueGeneratedNever();
        fleet.HasOne<WorldNpcMiningOperation>().WithMany().HasForeignKey(row => row.EncounterId).OnDelete(DeleteBehavior.Cascade);
        fleet.HasIndex(row => new { row.SystemId, row.PoolId }).IsUnique();
        fleet.Property(row => row.State).HasConversion(state => Serialize(state), saved => Deserialize(saved));
    }

    internal static void Upgrade(WorldDbContext world) =>
        world.Database.ExecuteSqlRaw(
            """
            CREATE TABLE IF NOT EXISTS WorldNpcMiningFleet (
                EncounterId INTEGER PRIMARY KEY REFERENCES WorldNpcMiningOperation(EncounterId) ON DELETE CASCADE,
            SystemId INTEGER NOT NULL, PoolId INTEGER NOT NULL CHECK (PoolId BETWEEN 1 AND 999), State TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_WorldNpcMiningFleet_SystemId_PoolId ON WorldNpcMiningFleet(SystemId, PoolId);
            """
        );

    internal static string Serialize(NpcMiningFleetState state) => JsonSerializer.Serialize(state);

    internal static NpcMiningFleetState Deserialize(string saved)
    {
        var state =
            JsonSerializer.Deserialize<NpcMiningFleetState>(saved)
            ?? throw new InvalidDataException("The saved mining fleet state is missing.");
        var members = state.ResponseIds;
        var enemies = state.Enemies;
        if (
            state.ResponseEndsAt < 0
            || members.IsDefault
            || members.Length > NpcMiningRules.DefenseCount
            || members.Any(id => id <= 0)
            || members.Distinct().Count() != members.Length
            || enemies.IsDefault
            || state.ResponseEndsAt is null && (members.Length != 0 || enemies.Length != 0)
            || enemies.Length > NpcMiningFleetRules.MaximumEnemies
            || enemies.Select(enemy => enemy.ShipId).Distinct().Count() != enemies.Length
            || enemies.Any(enemy =>
                enemy.ShipId <= 0
                || enemy.Damage.IsDefault
                || enemy.Damage.Length > NpcMiningFleetRules.MaximumDamageSamples
                || enemy.Damage.Any(sample => sample.At < 0 || !double.IsFinite(sample.Amount) || sample.Amount <= 0)
            )
        )
        {
            throw new InvalidDataException("The saved mining fleet has invalid enemy attribution.");
        }
        return state;
    }
}
