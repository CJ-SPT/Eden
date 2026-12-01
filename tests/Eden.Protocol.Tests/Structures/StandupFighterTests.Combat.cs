using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Combat;
using Eden.Protocol.Fighters;
using Eden.Protocol.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using static Eden.Protocol.Tests.Structures.StructureDefenseFixture;

namespace Eden.Protocol.Tests.Structures;

public sealed partial class StandupFighterTests
{
    [Fact]
    public void StandupPrimaryAndSalvoUseStructureLockAndPublishBeforeFlight()
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, squadron) = PrepareMobility(f, StandupTemplar);
        AddNpc(f, structure);
        SetTargetDefense(f.Db.Path, DogmaAttributeId.StructureHitPoints, 500_000);
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var combat = scope.ServiceProvider.GetRequiredService<IStandupFighterCombat>();
        var drones = scope.ServiceProvider.GetRequiredService<IPilotDrones>();
        var deck = scope.ServiceProvider.GetRequiredService<IPilotFighterDeck>();
        var handler = scope.ServiceProvider.GetRequiredService<FighterDeckHandler>();
        object?[] selection = [squadron];
        Assert.Same(PilotCallResult.None, Call("structureControl", "TakeControl", [structure.Id]));
        Assert.IsType<PilotCallResult.Success>(
            Call("fighterMgr", "LaunchFightersFromTubes", [new object?[] { (long)FighterDeckRules.FirstTube }])
        );
        Assert.IsType<PilotCallResult.Failure>(Activate(0));
        Assert.IsType<PilotCallResult.Failure>(Activate(FighterDeckRules.SecondarySlot));
        var token = gunner.StructureControl!.Token;
        Lock(f, token, Npc);
        PlaceAtNpc(f.Db.Path, structure.SystemId, squadron);

        Assert.IsType<PilotCallResult.Success>(Activate(0));
        Assert.Equal(DroneActivity.Fighting, Contact().Activity);
        Assert.Contains(gunner.NotificationsBeforeFlight.OfType<FighterAttackStarted>(), update => update.Squadron == squadron);
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        combat.AdvanceCombat(f.Clock.Now);
        Assert.Equal(f.Clock.Now, Contact().ShotAt);
        Assert.Equal(Npc, Contact().ShotTargetId);
        long shot = Contact().ShotAt;
        combat.AdvanceCombat(f.Clock.Now);
        Assert.Equal(shot, Contact().ShotAt);
        handler.Advance(gunner);
        handler.Advance(gunner);
        Assert.Single(gunner.NotificationsBeforeFlight.OfType<DamageMessageNotification>());

        var previous = Assert.Single(deck.Read(f.PilotId, structure.Id).Squadrons).Salvo!;
        var salvo = Activate(FighterDeckRules.SecondarySlot);
        Assert.True(salvo is PilotCallResult.Success, (salvo as PilotCallResult.Failure)?.Message);
        var current = Assert.Single(deck.Read(f.PilotId, structure.Id).Squadrons).Salvo!;
        Assert.Equal(previous.Charges - 1, current.Charges);
        Assert.Contains(gunner.NotificationsBeforeFlight.OfType<FighterSalvoStarted>(), update => update.Squadron == squadron);
        Assert.Equal(2, gunner.NotificationsBeforeFlight.OfType<DamageMessageNotification>().Count());
        Assert.IsType<PilotCallResult.Failure>(Activate(FighterDeckRules.SecondarySlot));

        Assert.Same(PilotCallResult.None, Call("dogmaIM", "RemoveTarget", [Npc]));
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        combat.AdvanceCombat(f.Clock.Now);
        handler.Advance(gunner);
        Assert.Equal(DroneActivity.Idle, Contact().Activity);
        Assert.Contains(gunner.NotificationsBeforeFlight.OfType<FighterAttackEnded>(), update => update.Squadron == squadron);
        Assert.True(Assert.Single(deck.Read(f.PilotId, structure.Id).Squadrons).SalvoActive);
        Assert.IsType<PilotCallResult.Success>(Call("fighterMgr", "RecallFightersToTubes", [selection]));
        Assert.False(Assert.Single(deck.Read(f.PilotId, structure.Id).Squadrons).SalvoActive);
        Assert.Contains(gunner.NotificationsBeforeFlight.OfType<FighterSecondaryEnded>(), update => update.Squadron == squadron);
        Assert.Same(PilotCallResult.None, Call("structureControl", "ReleaseControl", []));
        Assert.Throws<InvalidDataException>(() => combat.OrderAttack(token, [squadron], Npc, f.Clock.Now));

        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
        PilotCallResult Activate(long slot) => Call("fighterMgr", "CmdActivateAbilitySlots", [selection, slot, Npc]);
        DroneContact Contact() => Assert.Single(drones.List(structure.SystemId, f.Clock.Now), row => row.Id == squadron);
    }

    [Theory]
    [InlineData(StandupSiren)]
    [InlineData(47132)]
    public void StandupSupportEffectUsesStructureIdentityAndStopsOnRelease(int type)
    {
        using var f = StructureAttackTests.Prepare();
        var (structure, squadron) = PrepareMobility(f, type);
        AddNpc(f, structure);
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var combat = scope.ServiceProvider.GetRequiredService<IStandupFighterCombat>();
        var world = LiveWorld.Find(f.Db.Path)!;
        Assert.Same(PilotCallResult.None, Call("structureControl", "TakeControl", [structure.Id]));
        Assert.IsType<PilotCallResult.Success>(
            Call("fighterMgr", "LaunchFightersFromTubes", [new object?[] { (long)FighterDeckRules.FirstTube }])
        );
        Lock(f, gunner.StructureControl!.Token, Npc);
        PlaceAtNpc(f.Db.Path, structure.SystemId, squadron);
        Assert.IsType<PilotCallResult.Success>(Call("fighterMgr", "CmdActivateAbilitySlots", [new object?[] { squadron }, 0L, Npc]));
        f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
        combat.AdvanceCombat(f.Clock.Now);
        if (type == StandupSiren)
        {
            scope.ServiceProvider.GetRequiredService<IPilotTackle>().Sweep(f.Clock.Now);
            var tackle = world.Economy.Inspect(action => action.Set<WorldTackle>().Find(squadron));
            Assert.NotNull(tackle);
            Assert.Equal(structure.Id, tackle.SourceStructureId);
            Assert.Null(tackle.SourceShipId);
            Assert.Equal(Npc, tackle.TargetId);
            Assert.True(tackle.Strength > 0);
        }
        else
        {
            scope.ServiceProvider.GetRequiredService<IPilotElectronicWarfare>().Sweep(f.Clock.Now);
            var ecm = world.Economy.Inspect(action => action.Set<WorldPlayerEwar>().Find(squadron, Npc));
            Assert.NotNull(ecm);
            Assert.Equal(f.ShipId, ecm.SourceShipId);
        }
        Assert.Same(PilotCallResult.None, Call("structureControl", "ReleaseControl", []));
        Assert.Null(world.Economy.Inspect(action => action.Set<WorldTackle>().Find(squadron)));
        Assert.Null(world.Economy.Inspect(action => action.Set<WorldPlayerEwar>().Find(squadron, Npc)));
        Assert.Equal(DroneActivity.ReturningToBay, world.Economy.Inspect(action => action.Set<WorldDrone>().Find(squadron)!.Activity));

        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
    }

    [Fact]
    public void StandupBombRetainsPaidStructureAttributionAfterControlRelease()
    {
        using var f = StructureAttackTests.Prepare();
        using (CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath, writable: true))
        {
            const string site = "{\"security\":-0.1}";
            const string system = "{\"securityStatus\":-0.1}";
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/solarsystemcontent','30001392',{site})");
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ('client/systems','30001392',{system})");
        }
        var (structure, squadron) = PrepareMobility(f, StandupGungnir, Keepstar);
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var areas = scope.ServiceProvider.GetRequiredService<IPilotAreaWeapons>();
        var drones = scope.ServiceProvider.GetRequiredService<IPilotDrones>();
        var world = LiveWorld.Find(f.Db.Path)!;
        Assert.Same(PilotCallResult.None, Call("structureControl", "TakeControl", [structure.Id]));
        Assert.IsType<PilotCallResult.Success>(
            Call("fighterMgr", "LaunchFightersFromTubes", [new object?[] { (long)FighterDeckRules.FirstTube }])
        );
        var fighter = Assert.Single(drones.List(structure.SystemId, f.Clock.Now), row => row.Id == squadron);
        var aim = fighter.Position + new SpacePosition(0, 30_000, 0);
        var launch = Call(
            "fighterMgr",
            "CmdActivateAbilitySlots",
            [new object?[] { squadron }, (long)FighterDeckRules.SecondarySlot, new object?[] { aim.X, aim.Y, aim.Z }]
        );
        Assert.True(launch is PilotCallResult.Success, (launch as PilotCallResult.Failure)?.Message);
        var bomb = Assert.Single(areas.Projectiles(structure.SystemId, f.Clock.Now));
        Assert.Equal(structure.Id, bomb.SourceShipId);
        Assert.Same(PilotCallResult.None, Call("structureControl", "ReleaseControl", []));
        var flight = world.Economy.Inspect(action => action.Set<SavedAreaWeapon>().Find(bomb.Id)!.Flight());
        Assert.Equal(structure.Id, flight.Attacker!.EntityId);
        Assert.Equal(Keepstar, flight.Attacker.ShipTypeId);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(flight.ResolvesAt - f.Clock.Now));
        areas.Advance(structure.SystemId, f.Clock.Now);
        Assert.Empty(areas.Projectiles(structure.SystemId, f.Clock.Now));
        Assert.True(areas.Impacted(bomb.Id));

        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
    }

    [Fact]
    public void StandupShadowPaysAtTheExactSacrificeDeadlineAndLosesTheEntireSquadron()
    {
        const int shadow = 47123;
        using var f = StructureAttackTests.Prepare();
        var (structure, squadron) = PrepareMobility(f, shadow, Keepstar);
        AddNpc(f, structure);
        SetTargetDefense(f.Db.Path, (DogmaAttributeId)2433, 1);
        SetTargetDefense(f.Db.Path, DogmaAttributeId.StructureHitPoints, 1_000_000);
        using var scope = f.Db.Services.CreateScope();
        using var gunner = Session(f, scope, 1000001, 101);
        var router = scope.ServiceProvider.GetRequiredService<PilotCallRouter>();
        var combat = scope.ServiceProvider.GetRequiredService<IStandupFighterCombat>();
        var world = LiveWorld.Find(f.Db.Path)!;
        Assert.Same(PilotCallResult.None, Call("structureControl", "TakeControl", [structure.Id]));
        var launch = Call("fighterMgr", "LaunchFightersFromTubes", [new object?[] { (long)FighterDeckRules.FirstTube }]);
        Assert.True(launch is PilotCallResult.Success, (launch as PilotCallResult.Failure)?.Message);
        Lock(f, gunner.StructureControl!.Token, Npc);
        PlaceAtNpc(f.Db.Path, structure.SystemId, squadron);
        long slot = FighterDeckRules.SecondarySlot;
        object?[] selection = [squadron];
        Assert.IsType<PilotCallResult.Success>(Call("fighterMgr", "CmdActivateAbilitySlots", [selection, slot, Npc]));
        var cycle = Assert.Single(gunner.NotificationsBeforeFlight.OfType<FighterSacrificeStarted>()).Cycle;
        Assert.Equal(TimeSpan.FromSeconds(10).Ticks, cycle.EndsAt - cycle.StartedAt);
        Assert.IsType<PilotCallResult.Failure>(Call("fighterMgr", "CmdActivateAbilitySlots", [selection, slot, Npc]));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(cycle.EndsAt - f.Clock.Now - 1));
        combat.AdvanceCombat(f.Clock.Now);
        Assert.Equal(3, world.Economy.Inspect(action => action.Set<OwnedItem>().Find(squadron)!.Quantity));
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        combat.AdvanceCombat(f.Clock.Now);
        combat.AdvanceCombat(f.Clock.Now);
        var target = world.Economy.Inspect(action => action.Set<WorldNpc>().Find(Npc)!);
        var deck = scope.ServiceProvider.GetRequiredService<IPilotFighterDeck>().Read(f.PilotId, structure.Id);
        Assert.Empty(deck.Squadrons);
        Assert.Empty(deck.Tubes);
        Assert.Null(world.Economy.Inspect(action => action.Set<WorldDrone>().Find(squadron)!.SystemId));
        Assert.True(target.StructureDamage > 0);

        PilotCallResult Call(string service, string method, object?[] args) => router.Call(gunner, service, method, args, _ => { });
    }

    private static void PlaceAtNpc(string path, int system, long squadron)
    {
        using var action = LiveWorld.Find(path)!.Economy.Begin(new(systems: [system]));
        var target = action.Set<WorldNpc>().Find(Npc)!;
        var fighter = action.Set<WorldDrone>().Find(squadron)!;
        (fighter.X, fighter.Y, fighter.Z) = (target.X, target.Y, target.Z);
        action.Commit();
    }

    private static void SetTargetDefense(string path, DogmaAttributeId attribute, double amount)
    {
        using CatalogDbContext catalog = new(new WorldDatabase(path).CatalogPath, writable: true);
        const int fixtureTarget = 601;
        catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES ({fixtureTarget},{(int)attribute},{amount})");
    }
}
