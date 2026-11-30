using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Targeting;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Persistence;

public sealed class SpaceBoardingTests
{
    private const long OwnerAccount = 1000001;
    private const long GuestAccount = 1000002;
    private const int TritaniumType = 34;
    private static readonly SpacePosition s_departure = new(800_000_000, -400_000_000, 300_000_000);

    [Fact]
    public async Task EjectAndReboardKeepTheSameFittedHullAcrossCheckpointReopen()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(377);
        long cargo = f.Grant(TritaniumType, 20, cargo: true);
        var start = f.Db.Store.FindPilot(OwnerAccount)!;
        f.Db.Store.SetPosition(start.ShipId, s_departure, start.SystemId);
        using (WorldDbContext initial = new(f.Db.Path))
        {
            var health =
                initial.Set<ShipHealthState>().Find(start.ShipId) ?? initial.Add(new ShipHealthState { ShipId = start.ShipId }).Entity;
            health.ArmorDamage = 2;
            health.UpdatedAt = f.Clock.Now;
            var watch =
                initial.Set<SavedCrimewatch>().Find(start.PilotId)
                ?? initial.Add(new SavedCrimewatch { PilotId = start.PilotId, SystemId = start.SystemId }).Entity;
            watch.WeaponsActive = f.Clock.Now;
            watch.WeaponsUntil = f.Clock.Now + TimeSpan.TicksPerSecond;
            initial.SaveChanges();
        }
        var database = new WorldDatabase(f.Db.Path);
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var departure = new SpaceShipDeparture(start.SystemId, s_departure, new(160, 0, 0));
        DockedPilot capsule;
        using (LiveWorld live = new(database, f.Clock, combatObjects: false))
        {
            Assert.Throws<InvalidDataException>(() => boarding.Eject(start.PilotId, start.ShipId, departure));
            Assert.Empty(boarding.List(start.SystemId, s_departure));
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            var transition = boarding.Eject(start.PilotId, start.ShipId, departure);
            capsule = transition.Pilot;
            Assert.Equal(FleetDefinitions.CapsuleGroup, capsule.ShipGroupId);
            Assert.NotEqual(start.ShipId, capsule.ShipId);
            Assert.Equal(start.ShipId, Assert.IsType<VacantShipContact>(transition.Vacated).Id);
            Assert.Equal(departure.Velocity, Assert.Single(boarding.List(start.SystemId, s_departure)).Velocity);
            Assert.Throws<InvalidDataException>(() => boarding.Board(start.PilotId, capsule.ShipId, start.ShipId, At(capsule)));
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, combatObjects: false))
        {
            f.Clock.AdvanceWallTime(SpaceBoardingRules.SessionChangeDelay);
            var idle = Assert.Single(boarding.List(start.SystemId, s_departure));
            Assert.Equal(start.ShipId, idle.Id);
            Assert.Equal(start.ShipTypeId, idle.TypeId);
            Assert.True(idle.Position.X > s_departure.X);
            Assert.InRange(idle.Velocity.X, 0, departure.Velocity.X - 1);
            using (var metrics = SessionPerformance.Begin("vacant hull reads", _ => { }, force: true)!)
            {
                var distant = s_departure + new SpacePosition(30_000_000, 0, 0);
                for (int sample = 0; sample < 5; sample++)
                {
                    Assert.Equal(idle, Assert.Single(boarding.List(start.SystemId, s_departure)));
                    Assert.Empty(boarding.List(start.SystemId, distant));
                }
                Assert.Equal((0, 0, 0), (metrics.Commands, metrics.Connections, metrics.FittingCalculations));
            }
            var next = boarding.Board(start.PilotId, capsule.ShipId, start.ShipId, At(capsule));
            Assert.Equal(start.ShipId, next.Pilot.ShipId);
            Assert.Equal(idle.Position, next.Pilot.Position);
            Assert.Equal(idle.Velocity, next.Velocity);
            Assert.Equal(start.ShipId, next.BoardedId);
            Assert.Empty(boarding.List(start.SystemId, s_departure));
            await reopened.FlushAsync();
        }

        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Ships.Find(capsule.ShipId));
        Assert.Equal(start.ShipId, saved.Pilots.Find(start.PilotId)!.ActiveShipId);
        Assert.All(new[] { module, cargo }, item => Assert.Equal(start.ShipId, saved.Set<OwnedItem>().Find(item)!.LocationId));
        Assert.Equal(2, saved.Set<ShipHealthState>().Find(start.ShipId)!.ArmorDamage);
    }

    [Fact]
    public async Task ForeignBoardingRejectsRangeAndThirdPartyLocksThenTransfersAssetsOnce()
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        long module = f.Fit(377);
        long cargo = f.Grant(TritaniumType, 20, cargo: true);
        var owner = f.Db.Store.FindPilot(OwnerAccount)!;
        var guest = f.Db.Store.FindPilot(GuestAccount)!;
        var far = s_departure + new SpacePosition(20_000, 0, 0);
        var near = s_departure + new SpacePosition(100, 0, 0);
        f.Db.Store.SetPosition(owner.ShipId, s_departure, owner.SystemId);
        f.Db.Store.SetPosition(guest.ShipId, far, owner.SystemId);
        using (LiveWorld live = new(new WorldDatabase(f.Db.Path), f.Clock, combatObjects: false))
        {
            var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
            var locks = f.Db.Services.GetRequiredService<IPilotTargetLocks>();
            var departure = new SpaceShipDeparture(owner.SystemId, s_departure, SpacePosition.Zero);
            var capsule = boarding.Eject(owner.PilotId, owner.ShipId, departure).Pilot;
            Assert.Throws<InvalidDataException>(() =>
                boarding.Board(guest.PilotId, guest.ShipId, owner.ShipId, new(owner.SystemId, far, SpacePosition.Zero))
            );

            f.Db.Store.SetPosition(guest.ShipId, near, owner.SystemId);
            locks.Add(capsule.ShipId, owner.ShipId);
            var arrives = new SpaceShipDeparture(owner.SystemId, near, SpacePosition.Zero);
            Assert.Throws<InvalidDataException>(() => boarding.Board(guest.PilotId, guest.ShipId, owner.ShipId, arrives));
            locks.Remove(capsule.ShipId, owner.ShipId);
            locks.Add(capsule.ShipId, owner.ShipId, silent: true);
            Assert.Empty(locks.Targeters(owner.ShipId));
            Assert.Throws<InvalidDataException>(() => boarding.Board(guest.PilotId, guest.ShipId, owner.ShipId, arrives));
            locks.Remove(capsule.ShipId, owner.ShipId);
            var boarded = boarding.Board(guest.PilotId, guest.ShipId, owner.ShipId, arrives);
            Assert.Equal(owner.ShipId, boarded.Pilot.ShipId);
            Assert.Equal(guest.PilotId, boarded.Pilot.PilotId);
            Assert.DoesNotContain(boarding.List(owner.SystemId, near), contact => contact.Id == owner.ShipId);
            Assert.Throws<InvalidDataException>(() => boarding.Board(guest.PilotId, guest.ShipId, owner.ShipId, arrives));
            await live.FlushAsync();
        }

        using WorldDbContext saved = new(f.Db.Path);
        Assert.Equal(guest.PilotId, saved.Ships.Find(owner.ShipId)!.OwnerId);
        Assert.All(
            new[] { module, cargo },
            item =>
            {
                var row = saved.Set<OwnedItem>().Find(item)!;
                Assert.Equal(guest.PilotId, row.OwnerId);
                Assert.Equal(owner.ShipId, row.LocationId);
            }
        );
    }

    private static SpaceShipDeparture At(DockedPilot pilot) => new(pilot.SystemId, pilot.Position!, SpacePosition.Zero);
}
