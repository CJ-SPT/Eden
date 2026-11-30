using Eden.Data.World.Combat;
using Eden.Data.World.Docking;
using Eden.Data.World.Insurance;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Insurance;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Targeting;
using Eden.Infrastructure.Diagnostics;
using Eden.Protocol.Flight;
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
    private const int RifterType = 587;
    private const int OrcaType = 28606;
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PilotedShipBumpsVacantHullAndBoardingUsesCheckpointedMotion(bool combatObjects)
    {
        using Fixture f = new();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        var owner = f.Db.Store.FindPilot(OwnerAccount)!;
        var guest = f.Db.Store.FindPilot(GuestAccount)!;
        int system = owner.SystemId;
        var approach = s_departure - new SpacePosition(owner.Flight.ShipRadius + guest.Flight.ShipRadius + 20, 0, 0);
        f.Db.Store.SetPosition(owner.ShipId, s_departure - new SpacePosition(1, 0, 0), system);
        f.Db.Store.SetPosition(guest.ShipId, approach, system);
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var movement = f.Db.Services.GetRequiredService<ISystemMotionStore>();
        var scanner = f.Db.Services.GetRequiredService<IPilotInformation>();
        VacantShipContact bumped;
        long capsule;
        using (LiveWorld live = new(database, f.Clock, combatObjects: combatObjects))
        {
            var runtime = live.CombatForSystem(system);
            Assert.Equal(combatObjects, runtime is not null);
            if (runtime is not null)
            {
                Assert.Equal(owner.ShipId, runtime.Health(owner.PilotId, f.Clock.Now)!.ShipId);
                runtime.PublishPilotPosition(owner.ShipId, system, s_departure);
                Assert.Contains(runtime.CaptureCheckpoint().Positions, position => position.ShipId == owner.ShipId);
            }
            var departed = boarding.Eject(owner.PilotId, owner.ShipId, new(system, s_departure, SpacePosition.Zero));
            capsule = departed.Pilot.ShipId;
            Assert.Equal(s_departure, departed.Pilot.Position);
            Assert.Equal(s_departure, Assert.IsType<VacantShipContact>(departed.Vacated).Position);
            var capsulePosition = s_departure + new SpacePosition(0, 500, 0);
            f.Db.Store.SetPosition(capsule, capsulePosition, system);
            if (runtime is not null)
            {
                Assert.Equal(capsule, runtime.Health(owner.PilotId, f.Clock.Now)!.ShipId);
                runtime.PublishPilotPosition(owner.ShipId, system, s_departure + new SpacePosition(30_000_000, 0, 0));
                Assert.DoesNotContain(runtime.CaptureCheckpoint().Positions, position => position.ShipId == owner.ShipId);
            }
            Assert.Equal(s_departure, ScannedHull(f.Clock.Now).Position);
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            NavigationState navigation = new();
            navigation.SetVelocity(new SpacePosition(240, 0, 0));
            const int stamp = 1;
            ShipMotion approaching = new(guest.ShipId, system, 0, approach, guest.Flight, navigation);
            var impact = Assert.Single(movement.Advance(system, stamp, f.Clock.Now, [approaching], [], f.Clock.Now));
            Assert.Equal(guest.ShipId, impact.Ship.Id);
            Assert.True(impact.Bumped);
            Assert.Equal(stamp, database.CollisionStamps[owner.ShipId]);
            bumped = Assert.Single(boarding.List(system, s_departure));
            Assert.Equal(owner.ShipId, bumped.Id);
            Assert.True(bumped.Position.X > s_departure.X);
            Assert.True(bumped.Velocity.X > 0);
            Assert.Equal(bumped.Position, ScannedHull(f.Clock.Now).Position);
            if (runtime is not null)
            {
                Assert.Equal(capsulePosition, runtime.CurrentShip(owner.PilotId).Position);
                Assert.DoesNotContain(runtime.CaptureCheckpoint().Positions, position => position.ShipId == owner.ShipId);
            }
            await live.FlushAsync();
        }

        var fallback = SpaceBoardingRules.Drift(bumped.Position, bumped.Velocity, bumped.Flight, TimeSpan.FromSeconds(1)).Position;
        Assert.Equal(fallback, ScannedHull(f.Clock.Now + TimeSpan.TicksPerSecond).Position);
        using (LiveWorld reopened = new(database, f.Clock, combatObjects: combatObjects))
        {
            Assert.Equal(bumped, Assert.Single(boarding.List(system, s_departure)));
            f.Clock.AdvanceWallTime(SpaceBoardingRules.SessionChangeDelay - TimeSpan.FromSeconds(1));
            var drift = Assert.Single(boarding.List(system, s_departure));
            Assert.True(drift.Position.X > bumped.Position.X);
            Assert.Equal(drift.Position, ScannedHull(f.Clock.Now).Position);
            var boarded = boarding.Board(owner.PilotId, capsule, owner.ShipId, At(f.Db.Store.FindPilot(OwnerAccount)!));
            Assert.Equal(owner.ShipId, boarded.Pilot.ShipId);
            Assert.Equal(drift.Position, boarded.Pilot.Position);
            Assert.Equal(drift.Velocity, boarded.Velocity);
            Assert.Empty(boarding.List(system, s_departure));
            f.Clock.AdvanceWallTime(TimeSpan.FromSeconds(1));
            Assert.Equal(drift.Position, ScannedHull(f.Clock.Now).Position);
            await reopened.FlushAsync();
        }

        using WorldDbContext saved = new(f.Db.Path);
        Assert.Null(saved.Ships.Find(capsule));
        Assert.Equal(owner.ShipId, saved.Pilots.Find(owner.PilotId)!.ActiveShipId);

        DirectionalScanContact ScannedHull(long at) =>
            Assert.Single(
                scanner.Directional(guest.PilotId, Math.Tau, 100_000, new SpacePosition(1, 0, 0), at),
                contact => contact.Id == owner.ShipId
            );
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

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ScoopMovesSameFittedVacantHullIntoMaintenanceBayAcrossCheckpoint(bool combatObjects)
    {
        using Fixture f = PrepareMaintenanceBay();
        long host = f.ShipId;
        long rifter = SmallHullTests.Board(f, RifterType);
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        long module = f.Fit(561);
        long cargo = f.Grant(215, 250, cargo: true);
        fleet.Board(f.PilotId, host, rifter);
        var pilot = f.Db.Store.FindPilot(OwnerAccount)!;
        int system = pilot.SystemId;
        f.Db.Store.SetPosition(host, s_departure, system);
        StageVacantHull(f, rifter, system, s_departure);
        InsurancePolicy policy;
        using (WorldDbContext initial = new(f.Db.Path))
        {
            initial.Add(
                new ShipHealthState
                {
                    ShipId = rifter,
                    ArmorDamage = 2,
                    StructureDamage = 3,
                    UpdatedAt = f.Clock.Now,
                }
            );
            var insurance = initial
                .Add(
                    new SavedInsurancePolicy
                    {
                        ShipId = rifter,
                        PilotId = f.PilotId,
                        TypeId = RifterType,
                        Level = InsuranceLevel.Basic,
                        ValueCents = 40_000_000,
                        PremiumCents = 2_000_000,
                        StartTime = f.Clock.Now,
                        EndTime = f.Clock.Now + TimeSpan.FromDays(84).Ticks,
                    }
                )
                .Entity;
            initial.SaveChanges();
            policy = insurance.Snapshot();
        }

        var maintenance = f.Db.Services.GetRequiredService<IPilotShipMaintenance>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var locks = f.Db.Services.GetRequiredService<IPilotTargetLocks>();
        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        using (LiveWorld live = new(database, f.Clock, combatObjects: combatObjects))
        {
            var contact = Assert.Single(boarding.List(system, s_departure));
            Assert.Equal(rifter, contact.Id);
            double edge = pilot.Flight.ShipRadius + contact.Flight.ShipRadius + ShipSharingRules.TransferRange;
            f.Db.Store.SetPosition(host, contact.Position + new SpacePosition(edge + 1, 0, 0), system);
            var tooFar = Assert.Throws<ShipScoopRejected>(() => maintenance.Scoop(f.PilotId, host, rifter));
            Assert.Equal(ShipScoopFailure.TooFar, tooFar.Failure);
            Assert.Equal(RifterType, tooFar.TypeId);
            Assert.Equal(ShipSharingRules.TransferRange + 1, tooFar.Distance);
            Assert.Empty(maintenance.Bay(f.PilotId, host)!.Vessels);

            f.Db.Store.SetPosition(host, contact.Position + new SpacePosition(edge - 1, 0, 0), system);
            locks.Add(host, rifter, silent: true);
            Assert.Empty(locks.Targeters(rifter));
            var targeted = Assert.Throws<ShipScoopRejected>(() => maintenance.Scoop(f.PilotId, host, rifter));
            Assert.Equal(ShipScoopFailure.Targeted, targeted.Failure);
            locks.Remove(host, rifter);

            var recovered = maintenance.Scoop(f.PilotId, host, rifter);
            Assert.Equal(rifter, recovered.Item.Id);
            Assert.Equal(host, recovered.Item.LocationId);
            Assert.Equal((int)InventoryFlag.ShipMaintenanceBay, recovered.Item.FlagId);
            Assert.True(recovered.Item.Singleton);
            Assert.Equal(recovered.Item with { LocationId = system, FlagId = (int)InventoryFlag.AutoFit }, recovered.Previous);
            Assert.Equal(host, f.Db.Store.FindPilot(OwnerAccount)!.ShipId);
            Assert.Equal(recovered.Item, Assert.Single(maintenance.Bay(f.PilotId, host)!.Vessels));
            Assert.Empty(boarding.List(system, s_departure));
            f.Db.Store.SetPosition(rifter, s_departure, system);
            if (combatObjects)
            {
                var runtime = live.CombatForSystem(system)!;
                runtime.PublishPilotPosition(rifter, system, s_departure);
                Assert.DoesNotContain(runtime.CaptureCheckpoint().Positions, position => position.ShipId == rifter);
            }
            Assert.Empty(boarding.List(system, s_departure));
            Assert.Throws<InvalidDataException>(() => maintenance.Scoop(f.PilotId, host, rifter));
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, combatObjects: combatObjects))
        {
            Assert.Empty(boarding.List(system, s_departure));
            Assert.Equal(rifter, Assert.Single(maintenance.Bay(f.PilotId, host)!.Vessels).Id);
        }
        using WorldDbContext saved = new(f.Db.Path);
        var stored = saved.Ships.Find(rifter)!;
        Assert.Equal(host, stored.StoredInId);
        Assert.Equal((int)InventoryFlag.ShipMaintenanceBay, stored.StorageFlagId);
        Assert.Null(saved.Positions.Find(rifter));
        Assert.Null(saved.Set<SavedVacantShip>().Find(rifter));
        var fitted = saved.Set<OwnedItem>().Find(module)!;
        Assert.Equal(rifter, fitted.LocationId);
        Assert.Equal(561, fitted.TypeId);
        Assert.True(fitted.Online);
        var ammunition = saved.Set<OwnedItem>().Find(cargo)!;
        Assert.Equal(rifter, ammunition.LocationId);
        Assert.Equal((int)InventoryFlag.Cargo, ammunition.FlagId);
        Assert.Equal(250, ammunition.Quantity);
        var health = saved.Set<ShipHealthState>().Find(rifter)!;
        Assert.Equal(2, health.ArmorDamage);
        Assert.Equal(3, health.StructureDamage);
        var savedPolicy = saved.Set<SavedInsurancePolicy>().Find(policy.Id)!;
        Assert.Equal(InsurancePolicyStatus.Active, savedPolicy.Status);
        Assert.Equal(policy, savedPolicy.Snapshot());
    }

    [Fact]
    public void ScoopRejectsForeignOccupiedOversizedAndDisallowedCargoHulls()
    {
        using Fixture f = PrepareMaintenanceBay();
        long host = f.ShipId;
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        long oversized = Assert.Single(fleet.Assemble(f.PilotId, [f.Grant(OrcaType)], "Vacant Orca").ShipIds);
        long rifter = SmallHullTests.Board(f, RifterType);
        long cargo = f.Grant(TritaniumType, 20, cargo: true);
        fleet.Board(f.PilotId, host, rifter);
        var owner = f.Db.Store.FindPilot(OwnerAccount)!;
        var guest = f.Db.Store.FindPilot(GuestAccount)!;
        int system = owner.SystemId;
        f.Db.Store.SetPosition(host, s_departure, system);
        f.Db.Store.SetPosition(guest.ShipId, s_departure, system);
        StageVacantHull(f, rifter, system, s_departure);
        StageVacantHull(f, oversized, system, s_departure);
        var maintenance = f.Db.Services.GetRequiredService<IPilotShipMaintenance>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        var guestDeparture = new SpaceShipDeparture(system, s_departure, SpacePosition.Zero);
        var foreign = boarding.Eject(guest.PilotId, guest.ShipId, guestDeparture);
        Assert.Equal(guest.ShipId, Assert.IsType<VacantShipContact>(foreign.Vacated).Id);
        var occupied = Assert.Throws<ShipScoopRejected>(() => maintenance.Scoop(f.PilotId, host, host));
        Assert.Equal(ShipScoopFailure.InUse, occupied.Failure);
        Assert.Throws<InvalidDataException>(() => maintenance.Scoop(f.PilotId, host, guest.ShipId));
        Assert.Throws<InvalidDataException>(() => maintenance.Scoop(f.PilotId, host, rifter));
        Assert.Throws<InvalidDataException>(() => maintenance.Scoop(f.PilotId, host, oversized));
        Assert.Empty(maintenance.Bay(f.PilotId, host)!.Vessels);
        Assert.Equal(new[] { guest.ShipId, oversized, rifter }, boarding.List(system, s_departure).Select(contact => contact.Id));
        Assert.Equal(rifter, Assert.Single(f.Inventory.List(f.PilotId, rifter), item => item.Id == cargo).LocationId);
    }

    [Fact]
    public async Task LaunchFromOwnBayRetainsFittedHullAndVacancyAcrossCheckpoint()
    {
        using Fixture f = PrepareMaintenanceBay();
        const int maintenanceFlag = (int)InventoryFlag.ShipMaintenanceBay;
        long carrier = f.ShipId;
        long rifter = SmallHullTests.Board(f, RifterType);
        long module = f.Fit(561);
        long cargo = f.Grant(215, 250, cargo: true);
        var contents = f.Inventory.List(f.PilotId, rifter).Where(item => item.Id == module || item.Id == cargo).ToArray();
        Assert.Equal(2, contents.Length);
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        fleet.Board(f.PilotId, carrier, rifter);
        f.Inventory.Move(f.PilotId, [rifter], f.StationId, carrier, maintenanceFlag, null);
        var pilot = f.Db.Store.FindPilot(OwnerAccount)!;
        int system = pilot.SystemId;
        f.Db.Store.SetPosition(carrier, s_departure, system);

        var database = f.Db.Services.GetRequiredService<WorldDatabase>();
        var maintenance = f.Db.Services.GetRequiredService<IPilotShipMaintenance>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        SpacePosition heading = new(0, 0, -4);
        var expectedPosition = s_departure + new SpacePosition(0, 0, -(pilot.Flight.ShipRadius + 275));
        VacantShipContact launched;
        using (LiveWorld live = new(database, f.Clock, combatObjects: false))
        {
            var stored = Assert.Single(maintenance.Bay(f.PilotId, carrier)!.Vessels);
            Assert.Equal(rifter, stored.Id);
            Assert.Equal((carrier, maintenanceFlag), (stored.LocationId, stored.FlagId));
            Assert.Throws<InvalidDataException>(() => maintenance.Launch(f.PilotId, carrier, rifter, rifter, heading));
            Assert.Equal(stored, Assert.Single(maintenance.Bay(f.PilotId, carrier)!.Vessels));
            Assert.Empty(boarding.List(system, s_departure));

            var change = maintenance.Launch(f.PilotId, carrier, carrier, rifter, heading);
            Assert.Equal(stored, change.Previous);
            Assert.Equal(stored with { LocationId = system, FlagId = (int)InventoryFlag.AutoFit }, change.Item);
            Assert.Empty(maintenance.Bay(f.PilotId, carrier)!.Vessels);
            Assert.Equal(carrier, f.Db.Store.FindPilot(OwnerAccount)!.ShipId);
            launched = Assert.Single(boarding.List(system, s_departure));
            Assert.Equal(rifter, launched.Id);
            Assert.Equal(expectedPosition, launched.Position);
            Assert.Equal(SpacePosition.Zero, launched.Velocity);
            Assert.Throws<InvalidDataException>(() => maintenance.Launch(f.PilotId, carrier, carrier, rifter, heading));
            Assert.Equal(launched, Assert.Single(boarding.List(system, s_departure)));
            await live.FlushAsync();
        }

        using (LiveWorld reopened = new(database, f.Clock, combatObjects: false))
        {
            Assert.Equal(launched, Assert.Single(boarding.List(system, s_departure)));
            Assert.Empty(maintenance.Bay(f.PilotId, carrier)!.Vessels);
            Assert.Equal(contents, f.Inventory.List(f.PilotId, rifter));
        }
        using WorldDbContext saved = new(f.Db.Path);
        var hull = saved.Ships.Find(rifter)!;
        Assert.Equal(f.PilotId, hull.OwnerId);
        Assert.Null(hull.StoredInId);
        Assert.Equal(system, saved.Positions.Find(rifter)!.SystemId);
        Assert.Equal(system, saved.Set<SavedVacantShip>().Find(rifter)!.SystemId);
    }

    [Fact]
    public void SharedBayLaunchRequiresNearbyFleetAccessAndPreservesHullOwner()
    {
        using Fixture f = PrepareMaintenanceBay();
        long carrier = f.ShipId;
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        long rifter = Assert.Single(fleet.Assemble(f.PilotId, [f.Grant(RifterType)], "Shared launch").ShipIds);
        f.Inventory.Move(f.PilotId, [rifter], f.StationId, carrier, (int)InventoryFlag.ShipMaintenanceBay, null);
        int system = f.Db.Store.FindPilot(OwnerAccount)!.SystemId;
        long guestShip = f.Db.Store.FindPilot(GuestAccount)!.ShipId;
        f.Db.Store.SetPosition(carrier, s_departure, system);
        f.Db.Store.SetPosition(guestShip, s_departure + new SpacePosition(1000, 0, 0), system);

        var maintenance = f.Db.Services.GetRequiredService<IPilotShipMaintenance>();
        var sharing = f.Db.Services.GetRequiredService<IPilotShipSharing>();
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var fleets = f.Db.Services.GetRequiredService<ICooperativeFleets>();
        var space = f.Db.Services.GetRequiredService<SharedSpace>();
        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        var host = f.Db.Store.FindPilot(OwnerAccount)!;
        var guest = f.Db.Store.FindPilot(GuestAccount)!;
        Publish(host);
        Publish(guest);
        sharing.Configure(host.PilotId, carrier, new(null, null, true, null));
        Assert.Throws<InvalidDataException>(Launch);

        fleets.Update(Guid.NewGuid(), AsFleetPilot(host));
        fleets.Update(Guid.NewGuid(), AsFleetPilot(guest));
        long group = fleets.Create(host.PilotId).Id;
        fleets.Invite(host.PilotId, group, guest.PilotId, new(FleetRules.NoGroup, FleetRules.NoGroup, FleetRole.Member));
        fleets.Accept(guest.PilotId, group);
        Assert.Equal(rifter, Assert.Single(maintenance.Bay(guest.PilotId, carrier)!.Vessels).Id);

        f.Db.Store.SetPosition(guestShip, s_departure + new SpacePosition(20_000, 0, 0), system);
        Publish(f.Db.Store.FindPilot(GuestAccount)!);
        Assert.Throws<InvalidDataException>(Launch);
        Assert.Empty(boarding.List(system, s_departure));
        Assert.Equal(rifter, Assert.Single(maintenance.Bay(host.PilotId, carrier)!.Vessels).Id);

        f.Db.Store.SetPosition(guestShip, guest.Position, system);
        Publish(guest);
        var change = Launch();
        Assert.Equal(rifter, change.Item.Id);
        Assert.Equal(host.PilotId, change.Item.OwnerId);
        Assert.Equal(guestShip, f.Db.Store.FindPilot(GuestAccount)!.ShipId);
        Assert.Equal(carrier, f.Db.Store.FindPilot(OwnerAccount)!.ShipId);
        Assert.Empty(maintenance.Bay(host.PilotId, carrier)!.Vessels);
        var vacant = Assert.Single(boarding.List(system, s_departure));
        Assert.Equal(rifter, vacant.Id);
        Assert.Equal(s_departure + new SpacePosition(-(host.Flight.ShipRadius + 275), 0, 0), vacant.Position);

        InventoryChange Launch() => maintenance.Launch(guest.PilotId, guestShip, carrier, rifter, new(-1, 0, 0));
        void Publish(DockedPilot pilot) => space.Publish(new(PilotContact.From(pilot), SpacePosition.Zero, null, 0, null));
        static FleetPilot AsFleetPilot(DockedPilot pilot) =>
            new(pilot.PilotId, pilot.CorpId, pilot.ShipId, pilot.ShipTypeId, pilot.SystemId, pilot.Position);
    }

    private static Fixture PrepareMaintenanceBay()
    {
        var fixture = HullHoldTests.Prepare(OrcaType, HullClass.IndustrialCommand);
        PassiveCatalogFixture.LoadCapitalTravel(fixture.CatalogPath);
        PassiveCatalogFixture.LoadUtilityHulls(fixture.CatalogPath);
        return fixture;
    }

    private static void StageVacantHull(Fixture fixture, long hull, int system, SpacePosition position)
    {
        fixture.Db.Store.SetPosition(hull, position, system);
        using WorldDbContext world = new(fixture.Db.Path);
        world.Add(
            new SavedVacantShip
            {
                ShipId = hull,
                SystemId = system,
                DepartedAt = fixture.Clock.Now,
            }
        );
        world.SaveChanges();
    }

    private static SpaceShipDeparture At(DockedPilot pilot) => new(pilot.SystemId, pilot.Position!, SpacePosition.Zero);
}
