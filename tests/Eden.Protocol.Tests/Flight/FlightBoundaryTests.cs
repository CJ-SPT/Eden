using Eden.Data.World.Inventory;
using Eden.Data.World.Skills;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Skills;
using Eden.Protocol.Combat;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Skills;
using Eden.Protocol.Targeting;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed class FlightBoundaryTests
{
    private sealed class SimulatedPositions : IShipPositionStore
    {
        public void SetPosition(long shipId, SpacePosition? position, int? systemId = null) { }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RepeatedHullAndLocationTransitionsClearEffectsBeforeTheNextSnapshot(bool replaceHull)
    {
        using TestWorld db = new();
        var original = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        TestClock clock = new();
        using FlightSession flight = new(new SimulatedPositions(), original, clock, new SharedSpace(), []);
        flight.Snapshot();

        for (int cycle = 0; cycle < 3; cycle++)
        {
            flight.SetMiningEffect(new(11, 1, 99, clock.Now, 1000), true);
            flight.SetWeaponEffect(new(12, 2, 3, 99, clock.Now, 2000), true);
            flight.SetShieldBoostEffect(new(13, 4, clock.Now, 3000), true);
            flight.SetPropulsionEffect(new(new PropulsionModule(14, 5, 4000, 1, 1, 1, 1), clock.Now));
            flight.Updates.Clear();

            if (replaceHull)
            {
                long destroyed = flight.Pilot.ShipId;
                flight.BeginShipLoss();
                flight.ReplaceDestroyedShip(original with { ShipId = destroyed + 1 });
                Assert.Collection(
                    flight.Updates,
                    update => Assert.IsType<DestinyCommand.AddBalls>(update.Command),
                    update => Assert.Equal(new DestinyCommand.RemoveBall(destroyed, true), update.Command)
                );
            }
            else
            {
                flight.Relocate(original with { Position = new((cycle + 1) * 10_000, 0, 0) }, []);
            }

            flight.Updates.Clear();
            clock.Seconds++;
            flight.Snapshot();
            var state = Assert.IsType<DestinyCommand.SetState>(Assert.Single(flight.Updates).Command);
            Assert.Equal(flight.Pilot.ShipId, state.Snapshot.Ego);
            Assert.Equal(original.Flight, flight.Pilot.Flight);
            Assert.False(flight.Moving);
        }
    }

    [Fact]
    public void FittedReplacementIsPublishedInTheFirstOwnerAndObserverAddBalls()
    {
        using TestWorld db = new(liveWorld: true);
        const int skillType = (int)FittingSkill.CpuManagement;
        PassiveCatalogFixture.LoadStarterMarket(new WorldDatabase(db.Path).CatalogPath, new HashSet<int> { skillType });
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        var replacement = pilot with
        {
            Ship = pilot.Ship with { Id = 1000000000099, TypeId = (int)TechOneHullType.Merlin, GroupId = (int)HullClass.Frigate },
        };
        const long weapon = 2000000000099;
        const int weaponType = (int)CombatWeaponType.CivilianGatlingRailgun;
        const int highSlot = (int)InventoryFlag.HighSlot0;
        using (WorldDbContext world = new(db.Path))
        {
            var skill =
                world.Set<PilotSkill>().Find(pilot.PilotId, skillType)
                ?? world.Add(new PilotSkill { PilotId = pilot.PilotId, TypeId = skillType }).Entity;
            skill.Points = TrainedSkill.PointsForLevel(1, 1);
            world.Add(
                new OwnedItem
                {
                    Id = weapon,
                    TypeId = weaponType,
                    OwnerId = pilot.PilotId,
                    LocationId = replacement.ShipId,
                    FlagId = highSlot,
                    Quantity = 1,
                    Singleton = true,
                }
            );
            world.SaveChanges();
        }

        using var scope = db.Services.CreateScope();
        TestClock clock = new();
        SharedSpace space = new();
        using PilotCallContext context = new(
            1000001,
            pilot.Account,
            [pilot],
            p => new(db.Store, p, clock, space, [], [new(100, weaponType, highSlot)]),
            1,
            SignedSettings.Empty
        );
        context.Select(pilot);
        context.Flight.Snapshot();
        context.Flight.Updates.Clear();
        var viewer = db.Store.FindPilot(1000002)! with
        {
            Position = new(500, 0, 0),
            CurrentSystem = pilot.CurrentSystem ?? pilot.Home.System,
        };
        using FlightSession observer = new(db.Store, viewer, clock, space, []);
        observer.Snapshot();
        Assert.Contains(observer.VisiblePeers, peer => peer.Pilot.ShipId == pilot.ShipId);
        observer.Updates.Clear();

        scope.ServiceProvider.GetRequiredService<ShipLossCoordinator>().Replace(context, replacement);
        Assert.Collection(
            context.Flight.Updates,
            update => CheckAddition(Assert.IsType<DestinyCommand.AddBalls>(update.Command)),
            update => Assert.Equal(new DestinyCommand.RemoveBall(pilot.ShipId, true), update.Command)
        );
        observer.RefreshPeers();
        CheckAddition(Assert.Single(observer.Updates.Select(u => u.Command).OfType<DestinyCommand.AddBalls>()));
        var brain = Assert.Single(context.Notifications.OfType<ServerBrainUpdated>()).Brain;
        var matter = BlueRead.Tuple(BlueMarshal.Decode(brain.GrayMatter), 3);
        var shipEffects = Assert.IsType<List<object?>>(matter[1]);
        Assert.NotEmpty(shipEffects);
        Assert.All(
            shipEffects,
            effect => Assert.Equal(replacement.ShipId, BlueRead.Fields(Assert.IsType<BlueNewObject>(effect).State)["toItemID"])
        );

        void CheckAddition(DestinyCommand.AddBalls addition)
        {
            var slim = Assert.IsType<ShipSlimItem>(Assert.Single(addition.Addition.Slims));
            var decoded = Assert.IsType<BlueInstance>(BlueMarshal.Decode(BlueMarshal.Encode(slim)));
            var fields = BlueRead.Fields(decoded.State);
            Assert.Equal(replacement.ShipId, fields["itemID"]);
            var module = Assert.Single(Assert.IsType<List<object?>>(fields["modules"]));
            Assert.Equal(new object?[] { weapon, (long)weaponType, (long)highSlot }, BlueRead.Tuple(module, 3));
        }
    }

    private sealed class CountingHealth(IPilotHealth inner) : IPilotHealth
    {
        public int Reads { get; private set; }

        public ShipHealth Read(long pilotId, long now)
        {
            Reads++;
            return inner.Read(pilotId, now);
        }

        public bool WasDestroyed(long shipId) => inner.WasDestroyed(shipId);
    }

    private sealed class QuietCombat : INpcCombat
    {
        public int Disengagements { get; private set; }

        public void Acquire(IReadOnlyList<NpcTargetCandidate> candidates, long now) { }

        public IReadOnlyList<long> Aggressors(long shipId) => [];

        public NpcShot? Fire(long pilotId, long shipId, long npcId, SpacePosition velocity, long now, double roll, int destinyStamp) =>
            null;

        public void Disengage(long shipId, long? npcId = null) => Disengagements++;
    }

    [Fact]
    public void SnapshotPublishesTheSameHealthSampleItSerializes()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)! with { Position = SpacePosition.Zero };
        CountingHealth health = new(db.Services.GetRequiredService<IPilotHealth>());
        SharedSpace space = new();
        using FlightSession flight = new(db.Store, pilot, TimeProvider.System, space, [], health: health);
        flight.Snapshot();
        Assert.Equal(1, health.Reads);
        var snapshot = Assert.IsType<DestinyCommand.SetState>(Assert.Single(flight.Updates).Command).Snapshot;
        var peer = Assert.Single(space.Peers(pilot with { ShipId = long.MaxValue }));
        Assert.Equal(pilot.ShipId, snapshot.Ego);
        Assert.Contains(peer.Pilot.ShipId, snapshot.Damage.Keys);
    }

    [Fact]
    public void ProductionFactoryWiresHealthAndDockedTicksDisengageOnlyOnce()
    {
        using TestWorld db = new();
        using var scope = db.Services.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<FlightSessionFactory>();
        var pilot = db.Store.FindPilot(1000001)!;
        using PilotCallContext context = new(1000001, pilot.Account, [pilot], factory.Create, 1, SignedSettings.Empty);
        context.Select(pilot);
        QuietCombat combat = new();
        using NpcCombatHandler handler = new(
            TimeProvider.System,
            combat,
            new SharedTargetLocks(),
            scope.ServiceProvider.GetRequiredService<ShipLossCoordinator>(),
            db.Services.GetRequiredService<SharedSpace>()
        );
        handler.Enter(context);
        for (int tick = 0; tick < 100; tick++)
        {
            handler.Advance(context);
        }
        Assert.Equal(1, combat.Disengagements);
        Assert.Same(PilotCallResult.None, context.Flight.Execute(new FlightCommand.Undock(pilot.ShipId)));
        context.Flight.Snapshot();
        var snapshot = Assert.IsType<DestinyCommand.SetState>(Assert.Single(context.Flight.Updates).Command).Snapshot;
        Assert.Contains(pilot.ShipId, snapshot.Damage.Keys);
    }

    [Fact]
    public void EffectReplayPreservesFeatureOrderAndSuppressesUnchangedCycles()
    {
        using TestWorld db = new();
        var pilot = db.Store.FindPilot(1000001)!;
        ShipContact contact = new(
            PilotContact.From(pilot),
            SpacePosition.Zero,
            null,
            0,
            null,
            Mining: [new(11, 1, 99, 1, 1000)],
            Weapons: [new(12, 2, 3, 99, 1, 2000)],
            ShieldBoosts: [new(13, 4, 1, 3000)],
            Propulsion: new(new PropulsionModule(14, 5, 4000, 1, 1, 1, 1), 1)
        );
        List<DestinyCommand> commands = [];
        FlightEffects effects = new(commands.Add);
        effects.Replay(contact, null);
        Assert.Equal(new long?[] { 11, 12, 13, 14 }, commands.Cast<DestinyCommand.TimedSpecialEffect>().Select(c => c.ModuleId));
        Assert.All(commands.Cast<DestinyCommand.TimedSpecialEffect>(), c => Assert.True(c.Start));
        commands.Clear();
        effects.Replay(contact, contact);
        Assert.Empty(commands);
    }
}
