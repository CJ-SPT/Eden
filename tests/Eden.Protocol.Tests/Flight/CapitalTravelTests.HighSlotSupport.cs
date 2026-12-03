using Eden.Data.World.Drones;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.Flight;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Combat;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Theory]
    [InlineData(false, DroneActivity.Idle)]
    [InlineData(true, DroneActivity.Fighting)]
    public void CapitalSensorArrayProtectsADeployedFightersAttackOrderFromBurstEcm(bool active, DroneActivity afterBurst)
    {
        const int burstJammer = 580;
        const int badger = 648;
        using Fixture fixture = new(
            Archon,
            Helium,
            emitterHull: badger,
            extendCatalog: path =>
            {
                PassiveCatalogFixture.LoadUtilityHull(path, badger);
                PassiveCatalogFixture.LoadAreaWeapons(path);
            }
        );
        long array = fixture.FitCapitalModule(SupportModuleDefinitions.IntegratedSensorArray);
        long burst = fixture.FitCapitalModule(burstJammer, account: 1000002);
        var owner = fixture.Db.Store.FindPilot(1000001)!;
        var jammer = fixture.Db.Store.FindPilot(1000002)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(owner.ShipId, origin, NullSystem);
        fixture.Db.Store.SetPosition(jammer.ShipId, origin + new SpacePosition(1000, 0, 0), NullSystem);
        long squadron = fixture.PutInFighterBay(Templar, 3);
        using Client carrier = fixture.Select(1000001);
        var deck = fixture.Db.Services.GetRequiredService<IPilotFighterDeck>();
        deck.Load(owner.PilotId, owner.ShipId, squadron, FighterDeckRules.FirstTube);
        Assert.Equal(
            squadron,
            Assert.Single(deck.Launch(owner.PilotId, owner.ShipId, [FighterDeckRules.FirstTube], fixture.Clock.Now)).Squadron.SquadronId
        );
        var drones = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        DroneContact Contact() => Assert.Single(drones.List(NullSystem, fixture.Clock.Now), contact => contact.Id == squadron);
        fixture.Db.Store.SetPosition(jammer.ShipId, Contact().Position + new SpacePosition(1000, 0, 0), NullSystem);
        using Client shooter = fixture.Select(1000002);
        if (active)
        {
            Assert.IsType<PilotCallResult.Success>(
                carrier.Call("dogmaIM", "Activate", array, "moduleBonusIntegratedSensorArray", null, 0L)
            );
        }
        fixture
            .Db.Services.GetRequiredService<IPilotFighterOrders>()
            .OrderFighters(
                owner.PilotId,
                [squadron],
                DroneOrder.Engage,
                jammer.ShipId,
                new HashSet<long> { jammer.ShipId },
                fixture.Clock.Now
            );
        Assert.Equal(DroneActivity.Fighting, Contact().Activity);
        Assert.Equal(active ? 7.5 : 5, Contact().Profile.Sensors!.Value.Radar);

        var weapons = ActivatorUtilities.CreateInstance<AreaWeaponStore>(
            fixture.Db.Services,
            new WorldDatabase(fixture.Db.Path),
            fixture.Clock,
            new FixedSensorArrayEcmRoll()
        );
        // Six points of radar jamming succeed at a .9 roll against five sensor strength, but not against 7.5.
        var pulse = weapons.Activate(
            jammer.PilotId,
            jammer.ShipId,
            burst,
            DogmaEffect.BurstJammer,
            new(1, 0, 0),
            SpacePosition.Zero,
            null,
            fixture.Clock.Now
        );
        Assert.Equal(6, pulse.Module.Power.Jamming!.Radar);
        Assert.Equal(afterBurst, Contact().Activity);
        Assert.Equal(active ? jammer.ShipId : 0, Contact().TargetId);
        Assert.Equal(
            jammer.ShipId,
            fixture.Live.Economy.Inspect(world => world.Set<WorldDroneCombatTriggers>().Find(owner.ShipId)!.IncomingSourceId)
        );
    }

    private sealed class FixedSensorArrayEcmRoll : INpcEwarRoll
    {
        public double Next() => .9;
    }

    [Theory]
    [InlineData(Aeon, SupportModuleDefinitions.NetworkedSensorArray, "moduleBonusNetworkedSensorArray", 60)]
    [InlineData(Archon, SupportModuleDefinitions.IntegratedSensorArray, "moduleBonusIntegratedSensorArray", 120)]
    public async Task CapitalSensorArrayAppliesOnlyItsPaidProgramUntilTheDeadline(int hull, int array, string effect, int cycleSeconds)
    {
        using Fixture fixture = new(hull == Aeon ? Archon : hull, Helium, structures: hull == Aeon);
        if (hull == Aeon)
        {
            BoardAeon(fixture);
        }
        long module = fixture.FitCapitalModule(array);
        long microJump =
            array == SupportModuleDefinitions.IntegratedSensorArray ? fixture.FitCapitalModule(SpatialModuleRules.CapitalDrive) : 0;
        var ship = fixture.Db.Store.FindPilot(1000001)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(ship.ShipId, origin, NullSystem);
        using Client pilot = fixture.Select(1000001);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        var fighters = fixture.Db.Services.GetRequiredService<IPilotDrones>();
        var before = fitting.ShipAttributes(ship.PilotId);
        var baseRadar = fighters.Profile(ship.PilotId, Templar)!.Sensors!.Value.Radar;

        var activated = pilot.Call("dogmaIM", "Activate", module, effect, null, 0L);
        Assert.True(activated is PilotCallResult.Success, activated.ToString());
        var running = fitting.ShipAttributes(ship.PilotId);
        Assert.Equal(before[DogmaAttributeId.ScanResolution] * 6, running[DogmaAttributeId.ScanResolution], 5);
        Assert.Equal(before[DogmaAttributeId.RadarStrength] * 1.5, running[DogmaAttributeId.RadarStrength], 5);
        Assert.True(baseRadar > 0);
        Assert.Equal(baseRadar * 1.5, fighters.Profile(ship.PilotId, Templar)!.Sensors!.Value.Radar, 5);
        Assert.False(pilot.Context.Flight.MicrowarpdriveBlocked);
        Assert.IsType<PilotCallResult.Failure>(pilot.Context.Flight.Execute(new FlightCommand.WarpToPoint(1, new(2_000_000_000, 0, 0), 0)));
        if (microJump != 0)
        {
            Assert.Equal(before[DogmaAttributeId.MaxTargetRange] * 12, running[DogmaAttributeId.MaxTargetRange], 5);
            Assert.IsType<PilotCallResult.Success>(pilot.Call("dogmaIM", "Activate", microJump, "microJumpDrive", null, 0L));
        }
        Assert.Equal(1, running[DogmaAttributeId.DisallowDocking]);
        Assert.Equal(1, running[DogmaAttributeId.DisallowTethering]);
        Assert.IsType<PilotCallResult.Success>(pilot.Call("dogmaIM", "Deactivate", module, effect));
        fixture.Clock.Milliseconds += cycleSeconds * 1_000 - 1;
        await pilot.TickAsync();
        Assert.Equal(running[DogmaAttributeId.ScanResolution], fitting.ShipAttributes(ship.PilotId)[DogmaAttributeId.ScanResolution]);

        fixture.Clock.Milliseconds += 1;
        await pilot.TickAsync();
        Assert.Equal(before[DogmaAttributeId.ScanResolution], fitting.ShipAttributes(ship.PilotId)[DogmaAttributeId.ScanResolution]);
    }

    [Fact]
    public async Task MassEntanglersStackMassAndBlockWarpAndMicrowarpdriveDuringTheirCycles()
    {
        const int devoter = 12017;
        using Fixture fixture = new(devoter, Helium);
        long first = fixture.FitCapitalModule(SupportModuleDefinitions.MassEntangler);
        long second = fixture.FitCapitalModule(SupportModuleDefinitions.MassEntangler);
        long microWarpdrive = fixture.FitCapitalModule((int)PropulsionModuleType.FiveMnMicrowarpdriveI);
        var ship = fixture.Db.Store.FindPilot(1000001)!;
        var origin = new SpacePosition(1_000_000_000, 0, 0);
        fixture.Db.Store.SetPosition(ship.ShipId, origin, NullSystem);
        using Client pilot = fixture.Select(1000001);
        var fitting = fixture.Db.Services.GetRequiredService<IPilotFitting>();
        var before = fitting.ShipAttributes(ship.PilotId);

        Assert.IsType<PilotCallResult.Success>(pilot.Call("dogmaIM", "Activate", first, "massEntanglerEffect5", null, 0L));
        Assert.IsType<PilotCallResult.Success>(pilot.Call("dogmaIM", "Activate", second, "massEntanglerEffect5", null, 0L));
        var running = fitting.ShipAttributes(ship.PilotId);
        Assert.Equal(before[DogmaAttributeId.Mass] * .04, running[DogmaAttributeId.Mass], 5);
        Assert.Equal(running[DogmaAttributeId.Mass], pilot.Context.Flight.Pilot.Flight.Mass, 5);
        Assert.True(pilot.Context.Flight.MicrowarpdriveBlocked);
        Assert.IsType<PilotCallResult.Failure>(pilot.Call("dogmaIM", "Activate", microWarpdrive, "moduleBonusMicrowarpdrive", null, 0L));
        Assert.IsType<PilotCallResult.Failure>(pilot.Context.Flight.Execute(new FlightCommand.WarpToPoint(1, new(2_000_000_000, 0, 0), 0)));
        fixture.Clock.Seconds += 30;
        await pilot.TickAsync();
        Assert.False(pilot.Context.Flight.MicrowarpdriveBlocked);
        Assert.Equal(before[DogmaAttributeId.Mass], pilot.Context.Flight.Pilot.Flight.Mass);
    }

    [Fact]
    public async Task TacticalReclonerAdvertisesOneFleetEntryUntilThePaidCycleEnds()
    {
        using Fixture fixture = new(Archon, Helium, structures: true);
        BoardAeon(fixture);
        long module = fixture.FitCapitalModule(CapitalModeRules.TacticalRecloner);
        var ship = fixture.Db.Store.FindPilot(1000001)!;
        fixture.Db.Store.SetPosition(ship.ShipId, new(1_000_000_000, 0, 0), NullSystem);
        using Client host = fixture.Select(1000001);
        using Client wing = fixture.Select(1000002);
        fixture.Join(wing);

        Assert.IsType<PilotCallResult.Success>(host.Call("dogmaIM", "Activate", module, "cloneRespawnBay", null, 1L));
        var entry = Assert.Single(fixture.Travel.FleetRecloners(wing.Pilot.PilotId));
        Assert.Equal(new FleetRecloner(host.Pilot.PilotId, NullSystem), entry);
        await wing.TickAsync();
        Assert.Contains(wing.Packets, packet => ContainsText(packet, "OnFleetRespawnPointsUpdate"));
        var native = Assert.IsType<List<object?>>(
            BlueMarshal.Decode(BlueMarshal.Encode(Assert.Single(new FleetReclonersChanged([entry]).Arguments)))
        );
        var fields = BlueRead.Fields(Assert.IsType<BlueInstance>(Assert.Single(native)).State);
        Assert.Equal((long)NullSystem, fields["solarsystemID"]);
        Assert.Equal(host.Pilot.PilotId, BlueRead.Fields(Assert.IsType<BlueInstance>(fields["extraClientState"]).State)["characterID"]);

        Assert.IsType<PilotCallResult.Success>(host.Call("dogmaIM", "Deactivate", module, "cloneRespawnBay"));
        fixture.Clock.Milliseconds += 59_999;
        Assert.Single(fixture.Travel.FleetRecloners(wing.Pilot.PilotId));
        fixture.Clock.Milliseconds += 1;
        await host.TickAsync();
        wing.Packets.Clear();
        await wing.TickAsync();
        Assert.Empty(fixture.Travel.FleetRecloners(wing.Pilot.PilotId));
        Assert.Contains(wing.Packets, packet => ContainsText(packet, "OnFleetRespawnPointsUpdate"));
    }

    private static void BoardAeon(Fixture fixture)
    {
        var original = fixture.Db.Store.FindPilot(1000001)!;
        var point = new SpacePosition(10_000_000, 0, 0);
        long keepstar = fixture.AddUpwell(Keepstar, Jan, point, original.CorpId);
        fixture.Db.Store.SetPosition(original.ShipId, point, Jan);
        var docked = fixture.Db.Services.GetRequiredService<IStationDocking>().Dock(original.PilotId, original.ShipId, keepstar);
        fixture.AssembleAndBoard(docked, Aeon);
    }
}
