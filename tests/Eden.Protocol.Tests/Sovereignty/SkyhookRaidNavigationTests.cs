using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Structures;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Sovereignty;

public sealed class SkyhookRaidNavigationTests
{
    [Fact]
    public void SkyhookAggressionRefreshesPinnedWarpDisruptionThroughTheExactDeadline()
    {
        using SovereigntyCaptureFixture fixture = new();
        var hook = SovereigntyUpgradeTests.Deploy(fixture, workforce: true);
        long ship = fixture.Ship();
        long pilot = SovereigntyCaptureFixture.PilotId;
        var tackle = fixture.World.Services.GetRequiredService<IPilotTackle>();
        using var owner = fixture.Live.EnterPersistence("resident tackle test");
        Assert.Empty(tackle.Incoming(ship));

        void Aggress()
        {
            using var action = fixture.Live.Economy.Begin(new(pilots: [pilot], ships: [ship], systems: [hook.SystemId]));
            StructureCombatTargets.Aggress(action, pilot, hook.Id, hook.SystemId, fixture.Clock.Now, fixture.Clock.Now);
            action.Commit();
        }

        Aggress();
        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(19));
        Aggress();
        var effect = Assert.Single(tackle.Incoming(ship));
        Assert.Equal(hook.Id, effect.SourceShipId);
        Assert.Equal(DogmaEffect.AutomaticStructureWarpScramble, effect.Module.Effect);
        Assert.Equal(100, effect.Module.Strength);
        Assert.Equal(0, effect.Module.MwdBlock);
        Assert.Equal(fixture.Clock.Now + TimeSpan.FromSeconds(20).Ticks, effect.ExpiresAt);
        Assert.True(tackle.ShipAttributes(pilot)[DogmaAttributeId.WarpScrambleStatus] > 0);

        fixture.Clock.AdvanceWallTime(TimeSpan.FromSeconds(20) - TimeSpan.FromTicks(1));
        Assert.Single(tackle.Incoming(ship));
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        Assert.Empty(tackle.Incoming(ship));

        Aggress();
        using (var action = fixture.Live.Economy.Begin(new(systems: [hook.SystemId])))
        {
            action.Set<SavedStructure>().Find(hook.Id)!.State = StructureState.Destroyed;
            action.Commit();
        }
        Assert.Empty(tackle.Incoming(ship));
    }

    [Fact]
    public void ResidentLinkCapsMotionAndBlocksWarpAndSpatialModulesUntilTheExactDeadline()
    {
        TestClock clock = new();
        using TestWorld fixture = new(clock: clock, liveWorld: true);
        var pilot = fixture.Store.FindPilot(1000001)!;
        long ship = pilot.ShipId;
        var origin = pilot.Home.Position + new SpacePosition(100_000, 0, 0);
        fixture.Store.SetPosition(ship, origin);
        pilot = fixture.Store.FindPilot(1000001)!;
        var services = fixture.Services;
        using FlightSession flight = new(
            fixture.Store,
            pilot,
            clock,
            new(),
            [],
            skyhookRaids: services.GetRequiredService<ISkyhookRaidNavigation>()
        );
        flight.Snapshot();
        flight.SetBaseSpeed(1_600);
        flight.Updates.Clear();

        long deadline = clock.Now + SkyhookRaidRules.LinkDuration;
        using (var action = services.GetRequiredService<LiveWorld>().Economy.Begin(new(ships: [ship])))
        {
            action.Add(
                new SavedSovereigntySkyhook
                {
                    Id = StructureRules.FirstStructureId + 10_000,
                    SystemId = pilot.SystemId,
                    CorporationId = pilot.CorpId,
                    LinkedShipId = ship,
                    LinkEndsAt = deadline,
                }
            );
            action.Commit();
        }

        flight.RefreshSkyhookRaidLink();
        Assert.Equal(1000, flight.Pilot.Flight.MaxSpeed);
        var effects = Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.DbuffUpdated>()).Boosts;
        Assert.Equal(new[] { 4, 5, 6, 2426, 2427, 2428 }, effects.Select(row => row.CollectionId));
        Assert.All(effects, row => Assert.Equal(deadline, row.ExpiresAt));
        Assert.Equal(PilotCallResult.None, flight.Execute(new FlightCommand.Heading(1, 0, 0)));
        Assert.False(flight.CanChangeShipInSpace);
        Assert.True(flight.MicroJumpBlocked);

        var warp = new FlightCommand.WarpToPoint(-1, origin + new SpacePosition(1e9, 0, 0), 0);
        Assert.Equal(SkyhookShipLinkRules.TravelBlock, Assert.IsType<PilotCallResult.Failure>(flight.Execute(warp)).Message);
        Assert.False(flight.PreparingWarp);
        Assert.Equal(
            SkyhookShipLinkRules.TravelBlock,
            Assert
                .Throws<InvalidDataException>(() =>
                    services.GetRequiredService<IPilotWarpDrive>().Activate(pilot.PilotId, ship, 1e9, clock.Now)
                )
                .Message
        );

        var spatial = services.GetRequiredService<IPilotSpatialModules>();
        foreach (var effect in new[] { DogmaEffect.Cloaking, DogmaEffect.MicroJumpDrive, DogmaEffect.MicroJumpField })
        {
            Assert.Equal(
                SkyhookShipLinkRules.TravelBlock,
                Assert
                    .Throws<InvalidDataException>(() =>
                        spatial.Activate(pilot.PilotId, 1, effect, new(1, 0, 0), SpacePosition.Zero, clock.Now)
                    )
                    .Message
            );
        }

        clock.AdvanceWallTime(TimeSpan.FromTicks(SkyhookRaidRules.LinkDuration - 1));
        flight.Checkpoint();
        Assert.True(flight.SkyhookRaidLinkActive);
        flight.Updates.Clear();
        clock.AdvanceWallTime(TimeSpan.FromTicks(1));
        flight.Checkpoint();
        Assert.False(flight.SkyhookRaidLinkActive);
        Assert.Equal(1600, flight.Pilot.Flight.MaxSpeed);
        Assert.Empty(Assert.Single(flight.Updates.Select(update => update.Command).OfType<DestinyCommand.DbuffUpdated>()).Boosts);
        Assert.Equal(PilotCallResult.None, flight.Execute(warp));
    }
}
