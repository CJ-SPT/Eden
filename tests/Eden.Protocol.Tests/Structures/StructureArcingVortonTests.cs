using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Structures.StructureDefenseFixture;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureArcingVortonTests
{
    private const int Keepstar = 35834;
    private const int Launcher = 35928;
    private const int CapitalFixtureType = 601;
    private const double Shield = 20_000_000;

    [Fact]
    public void NativeArcingVortonPaysOnceAndChainsAtThePinnedDeadline()
    {
        using var f = StructureAttackTests.Prepare();
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            catalog.Database.ExecuteSql(
                $"INSERT OR IGNORE INTO DogmaAttribute VALUES ({(int)DogmaAttributeId.IsCapitalSize},{"isCapitalSize"})"
            );
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO TypeAttribute VALUES ({CapitalFixtureType},{(int)DogmaAttributeId.IsCapitalSize},{1})"
            );
            foreach (
                var attribute in new[]
                {
                    DogmaAttributeId.ShieldCapacity,
                    DogmaAttributeId.ArmorHitPoints,
                    DogmaAttributeId.StructureHitPoints,
                }
            )
            {
                catalog.Database.ExecuteSql(
                    $"INSERT OR REPLACE INTO TypeAttribute VALUES ({CapitalFixtureType},{(int)attribute},{Shield})"
                );
            }
            catalog.Database.ExecuteSql(
                $"INSERT OR REPLACE INTO TypeAttribute VALUES ({CapitalFixtureType},{(int)DogmaAttributeId.ShieldRechargeTime},{86400000})"
            );
        }
        var structure = f.Online(Keepstar);
        f.Db.Services.GetRequiredService<IStationDocking>().Dock(f.PilotId, f.ShipId, structure.Id);
        long module = f.Item(Launcher);
        var fitting = f.Db.Services.GetRequiredService<IPilotStructureFitting>();
        fitting.Fit(f.PilotId, structure.Id, [new(module)]);
        using (var action = StructureAttackTests.Scope(f))
        {
            Add(0, 1000);
            Add(1, 20_000);
            Add(2, 40_001);
            action.Commit();

            void Add(int offset, double distance)
            {
                double x = structure.Position.X + structure.Profile.Radius + distance;
                action.World.Add(
                    new WorldNpc
                    {
                        Id = Npc + offset,
                        TypeId = CapitalFixtureType,
                        SystemId = Fixture.SystemId,
                        X = x,
                        HomeX = x,
                        HomeY = 0,
                        HomeZ = 0,
                        ShieldCharge = Shield,
                        UpdatedAt = f.Clock.Now,
                        MotionAt = f.Clock.Now,
                    }
                );
            }
        }
        var areas = f.Db.Services.GetRequiredService<IPilotAreaWeapons>();
        var weapons = f.Db.Services.GetRequiredService<IPilotStructureWeapons>();
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
        var control = Call("structureControl", "TakeControl", [structure.Id]);
        Assert.True(control is PilotCallResult.Success, control.ToString());
        var token = gunner.StructureControl!.Token;
        Lock(f, token, Npc);
        object?[] activation = [module, "lightningWeapon", Npc, 100L];
        var fired = Call("dogmaIM", "Activate", activation);
        Assert.True(fired is PilotCallResult.Success, fired.ToString());
        Assert.IsType<PilotCallResult.Success>(Call("dogmaIM", "Activate", activation));
        var cycle = Assert.Single(weapons.Read(token));
        Assert.Equal(600_000, cycle.DurationMilliseconds);
        Assert.Equal(0, cycle.Repeats);
        Assert.Equal(DogmaEffect.StructureArcingVorton, cycle.Effect);
        Assert.Single(gunner.Notifications.OfType<ShipEffectChanged>(), change => change.Effect.Effect == cycle.Effect);
        f.Clock.AdvanceWallTime(TimeSpan.FromMilliseconds(13_750) - TimeSpan.FromTicks(1));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        Assert.Equal(0, Damage(Npc));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        double primary = Damage(Npc);
        Assert.InRange(primary, 1, 4_000_000);
        Assert.Equal(0.85 * primary, Damage(Npc + 1), 5);
        Assert.Equal(0, Damage(Npc + 2));
        areas.Advance(Fixture.SystemId, f.Clock.Now);
        Assert.Equal(primary, Damage(Npc));

        double Damage(long id)
        {
            using var action = StructureAttackTests.Scope(f);
            return Shield - action.World.Set<WorldNpc>().Find(id)!.ShieldCharge;
        }
    }
}
