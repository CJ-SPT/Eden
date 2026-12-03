using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Structures.StructureDefenseFixture;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureGuidedBombTests
{
    private const int Fortizar = 35833;
    private const int NpcType = 601;
    private const int Launcher = 35923;
    private const int HeavyBomb = 37849;
    private const int LightBomb = 37850;
    private const int FestivalLauncher = 47303;
    private const int CapsuleerDawnFirework = 47300;
    private const int CrimsonHelixFirework = 47301;
    private const double Shield = 100_000;

    [Theory]
    [InlineData(Launcher, HeavyBomb, false)]
    [InlineData(Launcher, LightBomb, false)]
    [InlineData(FestivalLauncher, CapsuleerDawnFirework, true)]
    [InlineData(FestivalLauncher, CrimsonHelixFirework, true)]
    public void NativeStandupLaunchPaysOneChargeAndSettlesTheCorrectImpact(int moduleType, int chargeType, bool cosmetic)
    {
        using var f = StructureAttackTests.Prepare();
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            foreach (
                var attribute in new[]
                {
                    DogmaAttributeId.ShieldCapacity,
                    DogmaAttributeId.ArmorHitPoints,
                    DogmaAttributeId.StructureHitPoints,
                }
            )
            {
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES ({NpcType},{(int)attribute},{Shield})");
            }
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO TypeAttribute VALUES ({NpcType},{(int)DogmaAttributeId.SignatureRadius},{400})"
            );
        }
        var structure = f.Online(Fortizar);
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        long module = f.Item(moduleType);
        f.Db.Services.GetRequiredService<IPilotStructureFitting>().Fit(f.PilotId, structure.Id, [new(module)]);
        var ammo = f.Db.Services.GetRequiredService<IPilotStructureAmmunition>();
        var loaded = ammo.Load(f.PilotId, structure.Id, [module], [f.Item(chargeType, 2)], f.ShipId);
        f.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(loaded.ReloadMilliseconds));
        using (var action = StructureAttackTests.Scope(f))
        {
            Add(0, 1000);
            Add(1, 11_000);
            Add(2, 31_000);
            action.Commit();

            void Add(int offset, double distance)
            {
                var point = structure.Position + new SpacePosition(structure.Profile.Radius + distance, 0, 0);
                action.World.Add(
                    new WorldNpc
                    {
                        Id = Npc + offset,
                        TypeId = NpcType,
                        SystemId = Fixture.SystemId,
                        X = point.X,
                        Y = point.Y,
                        Z = point.Z,
                        HomeX = point.X,
                        HomeY = point.Y,
                        HomeZ = point.Z,
                        ShieldCharge = Shield,
                        UpdatedAt = f.Clock.Now,
                        MotionAt = f.Clock.Now,
                    }
                );
            }
        }
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
        var control = Call("structureControl", "TakeControl", [structure.Id]);
        Assert.True(control is PilotCallResult.Success, control.ToString());
        Lock(f, gunner.StructureControl!.Token, Npc);
        var result = Call("dogmaIM", "Activate", [module, "useMissiles", Npc, 0L]);
        Assert.True(result is PilotCallResult.Success, result.ToString());
        Assert.Equal(1, Assert.Single(ammo.Read(f.PilotId, structure.Id)).Quantity);
        var missiles = f.Db.Services.GetRequiredService<IPilotMissiles>();
        var projectile = Assert.Single(missiles.List(Fixture.SystemId));
        Assert.Equal(cosmetic, projectile.Cosmetic);
        Assert.Equal(chargeType, projectile.TypeId);
        using (var launch = StructureAttackTests.Scope(f))
        {
            Assert.Equal(!cosmetic, StructureCombatTargets.Hostile(launch.World, structure.Id, Npc, f.Clock.Now));
        }
        for (int tick = 0; tick < 100 && missiles.List(Fixture.SystemId).Count > 0; tick++)
        {
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            missiles.Advance(Fixture.SystemId, f.Clock.Now);
        }
        Assert.Empty(missiles.List(Fixture.SystemId));
        using var read = StructureAttackTests.Scope(f);
        Assert.Equal(MissileFlightStatus.Impact, read.World.Set<WorldMissile>().Find(projectile.Id)!.Status);
        if (cosmetic)
        {
            Assert.Equal(Shield, read.World.Set<WorldNpc>().Find(Npc)!.ShieldCharge);
            Assert.Equal(Shield, read.World.Set<WorldNpc>().Find(Npc + 1)!.ShieldCharge);
        }
        else
        {
            Assert.True(read.World.Set<WorldNpc>().Find(Npc)!.ShieldCharge < Shield);
            Assert.True(read.World.Set<WorldNpc>().Find(Npc + 1)!.ShieldCharge < Shield);
        }
        Assert.Equal(Shield, read.World.Set<WorldNpc>().Find(Npc + 2)!.ShieldCharge);
    }
}
