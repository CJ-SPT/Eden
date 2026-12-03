using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Notifications;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.Notifications;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Structures;
using Eden.Server;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Eden.World.Structures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureReinforcementScheduleTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeScheduleValidatesTheBatchAndAppliesAtItsSavedDeadline(bool repairInProgress)
    {
        using Fixture f = new(liveWorld: true);
        var structure = f.Online();
        using var scope = f.Db.Services.CreateScope();
        var services = scope.ServiceProvider;
        var owner = f.Db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(
            1000001,
            owner.Account,
            [owner],
            services.GetRequiredService<FlightSessionFactory>().Create,
            42,
            SignedSettings.Empty
        );
        context.Select(owner);
        var router = services.GetRequiredService<PilotCallRouter>();
        object?[] target = [structure.Id, (long)structure.SystemId, (long)structure.Profile.TypeId];
        PilotCallResult Schedule(int weekday, int hour, List<object?> rows) =>
            router.Call(
                context,
                "structureVulnerability",
                "UpdateReinforceTimesFromClient",
                new object?[] { rows, (long)weekday, (long)hour },
                _ => { }
            );

        Assert.IsType<PilotCallResult.Failure>(Schedule(255, 6, [target, new object?[] { structure.Id, 1L, 1L }]));
        Assert.Null(f.Structures.Read(f.PilotId, structure.Id)!.PendingReinforcement);
        Assert.Equal(PilotCallResult.None, Schedule(255, 6, [target, target]));
        long applyAt = f.Clock.Now + 30 * TimeSpan.TicksPerDay;
        Assert.Equal(new StructureReinforcementSchedule(255, 6, applyAt), f.Structures.Read(f.PilotId, structure.Id)!.PendingReinforcement);
        f.Clock.AdvanceWallTime(TimeSpan.FromDays(1));
        Assert.Equal(PilotCallResult.None, Schedule(255, 6, [target]));
        Assert.Equal(applyAt, f.Structures.Read(f.PilotId, structure.Id)!.PendingReinforcement?.AppliesAt);
        Assert.Equal(PilotCallResult.None, Schedule(structure.ReinforceWeekday, structure.ReinforceHour, [target]));
        Assert.Null(f.Structures.Read(f.PilotId, structure.Id)!.PendingReinforcement);
        Assert.Equal(PilotCallResult.None, Schedule(255, 9, [target]));
        applyAt = f.Clock.Now + 30 * TimeSpan.TicksPerDay;
        var pending = f.Structures.Read(f.PilotId, structure.Id)!;
        var fields = BlueRead.Fields(Assert.IsType<BlueInstance>(new StructureInfoReply(pending, true).ToBlue()).State);
        Assert.Equal(structure.ReinforceHour, fields["reinforce_hour"]);
        Assert.Equal(9, fields["next_reinforce_hour"]);
        Assert.Equal(applyAt, fields["next_reinforce_apply"]);
        var inbox = f.Db.Services.GetRequiredService<IPilotInbox>();
        var notices = inbox.Read(f.PilotId, new(Group: InboxGroup.Structures));
        Assert.Equal(2, notices.Count);
        var latest = notices[0];
        Assert.Equal(InboxNotificationType.StructureReinforcementChanged, latest.Type);
        Assert.Equal(structure.Id, Assert.Single(latest.StructureReinforcement!.Structures).StructureId);
        Assert.Equal(applyAt, BlueRead.Fields(new InboxStructureReinforcementData(latest.StructureReinforcement).ToBlue())["timestamp"]);

        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        string copy = Path.Combine(Path.GetDirectoryName(f.Db.Path)!, "structure-reinforcement.sqlite");
        File.Copy(f.Db.Path, copy);
        using var reopened = ServerServices.Build(new(copy), f.Clock, population: new TestNpcPopulationSeeder(), liveWorld: true);
        var structures = reopened.GetRequiredService<IPilotStructures>();
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(applyAt - f.Clock.Now - 1));
        Assert.Equal(9, structures.Read(f.PilotId, structure.Id)!.PendingReinforcement?.Hour);
        var live = LiveWorld.Find(copy)!;
        using CatalogDbContext catalog = new(new WorldDatabase(copy).CatalogPath);
        long? repairAt = null;
        if (repairInProgress)
        {
            using var world = live.Economy.Begin(new(systems: [structure.SystemId]));
            repairAt = StructureBattlePersistence
                .Apply(world, catalog, PilotStructureStore.Require(world, structure.Id), new DamageVector(10, 0, 0, 0), f.Clock.Now)
                .Battle.RepairAt;
            Assert.NotNull(repairAt);
            world.Commit();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        if (repairAt is long repairDeadline)
        {
            var damaged = structures.Read(f.PilotId, structure.Id)!;
            Assert.Equal(structure.ReinforceHour, damaged.ReinforceHour);
            Assert.Equal(applyAt, damaged.PendingReinforcement?.AppliesAt);
            f.Clock.AdvanceWallTime(TimeSpan.FromTicks(repairDeadline - f.Clock.Now));
        }
        var active = structures.Read(f.PilotId, structure.Id)!;
        Assert.Null(active.PendingReinforcement);
        Assert.Equal(9, active.ReinforceHour);
        Assert.Equal(
            9,
            live.Economy.Inspect(world =>
                StructureBattlePersistence
                    .Context(world, catalog, PilotStructureStore.Require(world, structure.Id), f.Clock.Now)
                    .ReinforceHour
            )
        );
    }

    [Fact]
    public async Task Version277KeepsTheEffectiveScheduleWhenPendingColumnsAreAdded()
    {
        using Fixture f = new(liveWorld: true);
        var structure = f.Online();
        await LiveWorld.Find(f.Db.Path)!.FlushAsync();
        string copy = Path.Combine(Path.GetDirectoryName(f.Db.Path)!, "structure-reinforcement-v277.sqlite");
        File.Copy(f.Db.Path, copy);
        using (WorldDbContext old = new(copy))
        {
            old.Database.ExecuteSqlRaw(
                """
                ALTER TABLE WorldStructure DROP COLUMN NextReinforceWeekday;
                ALTER TABLE WorldStructure DROP COLUMN NextReinforceHour;
                ALTER TABLE WorldStructure DROP COLUMN NextReinforceApply;
                PRAGMA user_version=277;
                """
            );
        }
        WorldInitialization.Initialize(new WorldDatabase(copy));
        using WorldDbContext upgraded = new(copy);
        var saved = upgraded.Set<SavedStructure>().Find(structure.Id)!;
        Assert.Equal(structure.ReinforceWeekday, saved.ReinforceWeekday);
        Assert.Equal(structure.ReinforceHour, saved.ReinforceHour);
        Assert.Null(saved.NextReinforceApply);
    }
}
