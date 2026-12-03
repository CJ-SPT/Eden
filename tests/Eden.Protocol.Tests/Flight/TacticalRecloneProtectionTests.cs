using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Flight;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Combat;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class TacticalRecloneProtectionTests
{
    [Fact]
    public void ReplacementCapsuleRemainsVisibleAndRejectsDamageUntilItsPersistedDeadline()
    {
        TestClock clock = new();
        using TestWorld db = new(clock: clock);
        CapsuleTestData.Load(db);
        var initial = db.Store.FindPilot(1000001)!;
        using (WorldDbContext world = new(db.Path))
        {
            world.Set<Ship>().Find(initial.ShipId)!.TypeId = FleetDefinitions.CapsuleType;
            world.SaveChanges();
        }
        SpacePosition origin = new(1_000_000_000, 0, 0);
        db.Store.SetPosition(initial.ShipId, origin, initial.SystemId);
        var pilot = db.Store.FindPilot(1000001)!;
        var observer = db.Store.FindPilot(1000002)!;
        using LiveWorld live = new(new(db.Path), clock, _ => { });
        var space = db.Services.GetRequiredService<SharedSpace>();
        var spatial = db.Services.GetRequiredService<IPilotSpatialModules>();
        var defense = db.Services.GetRequiredService<IPilotHealth>().Read(pilot.PilotId, clock.Now).Defense;
        space.Publish(new(PilotContact.From(pilot), SpacePosition.Zero, null, 0, null));
        SpacePosition viewer = origin + new SpacePosition(1000, 0, 0);
        Assert.NotNull(space.FindTargetablePeer(pilot.SystemId, observer.ShipId, viewer, pilot.ShipId));

        long deadline = clock.Now + TacticalRecloneProtection.DurationTicks;
        TransactionParticipants participants = new(pilots: [pilot.PilotId]);
        using (var edit = live.Economy.Begin(participants))
        {
            TacticalRecloneProtection.Start(edit, pilot.ShipId, deadline);
            edit.Commit();
        }
        Assert.Equal(deadline, spatial.Status(pilot.ShipId).TacticalRecloneUntil);
        Assert.False(space.IsCloaked(pilot.ShipId));
        Assert.Contains(space.Peers(pilot.SystemId, observer.ShipId, viewer), contact => contact.Pilot.ShipId == pilot.ShipId);
        Assert.Null(space.FindTargetablePeer(pilot.SystemId, observer.ShipId, viewer, pilot.ShipId));
        Assert.True(space.IsAreaProtected(pilot.SystemId, pilot.ShipId));
        using (var checkpoint = Assert.IsType<WorldSnapshot>(live.CaptureSnapshot()))
        {
            checkpoint.Project();
            using WorldDbContext saved = new(checkpoint.Database);
            Assert.Equal(deadline, saved.Set<SpatialNavigationState>().Find(pilot.ShipId)!.TacticalRecloneUntil);
        }

        clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - clock.Now - 1));
        using (var edit = live.Economy.Begin(participants))
        {
            var blocked = PilotHealthStore.Apply(edit, pilot.ShipId, defense, new(100, 0, 0, 0), clock.Now);
            Assert.Equal(0, blocked.Applied);
            Assert.Equal(defense.Undamaged, blocked.Remaining);
        }
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.False(space.IsAreaProtected(pilot.SystemId, pilot.ShipId));
        Assert.NotNull(space.FindTargetablePeer(pilot.SystemId, observer.ShipId, viewer, pilot.ShipId));
        using (var edit = live.Economy.Begin(participants))
        {
            var hit = PilotHealthStore.Apply(edit, pilot.ShipId, defense, new(100, 0, 0, 0), clock.Now);
            Assert.True(hit.Applied > 0);
        }
    }
}
