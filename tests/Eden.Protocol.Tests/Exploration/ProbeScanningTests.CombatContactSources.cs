using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Exploration;

public sealed partial class ProbeScanningTests
{
    [Fact]
    public void CombatProbeSourcesSampleVacantMotionAndOnlyIncludeDeployedObjects()
    {
        const int warrior = 2486;
        const int templar = 23055;
        const int astrahus = 35832;
        using Fixture f = new();
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        PassiveCatalogFixture.LoadCombatDrones(f.CatalogPath);
        PassiveCatalogFixture.LoadStructures(f.CatalogPath);

        var scanner = f.Db.Store.FindPilot(1000001)!;
        var owner = f.Db.Store.FindPilot(1000002)!;
        int system = scanner.SystemId;
        var origin = new SpacePosition(scanner.X + 1_000_000, scanner.Y, scanner.Z);
        var departure = origin + new SpacePosition(1000, 0, 0);
        f.Db.Store.SetPosition(scanner.ShipId, origin);
        f.Db.Store.SetPosition(owner.ShipId, departure, system);
        using LiveWorld live = new(f.Db.Services.GetRequiredService<WorldDatabase>(), f.Clock, combatObjects: false);
        var boarding = f.Db.Services.GetRequiredService<IPilotSpaceBoarding>();
        var ejected = boarding.Eject(owner.PilotId, owner.ShipId, new(system, departure, new(240, 0, 0)));
        Assert.Equal(owner.ShipId, Assert.IsType<VacantShipContact>(ejected.Vacated).Id);

        long activeDrone;
        long bayDrone;
        long fighter;
        long structureId;
        var activeDronePosition = departure + new SpacePosition(0, 500, 0);
        var fighterPosition = departure + new SpacePosition(0, -500, 0);
        var structurePosition = departure + new SpacePosition(0, 0, 10_000);
        long unanchorAt = checked(f.Clock.Now + 2 * TimeSpan.TicksPerSecond);
        using (var setup = live.Economy.Begin(new(pilots: [scanner.PilotId], systems: [system])))
        {
            activeDrone = AddDrone(setup, warrior, activeDronePosition, system, InventoryFlag.None);
            bayDrone = AddDrone(setup, warrior, origin, scanner.ShipId, InventoryFlag.DroneBay);
            fighter = AddDrone(setup, templar, fighterPosition, system, InventoryFlag.None);
            structureId = setup.NextItemId();
            setup.Add(
                new SavedStructure
                {
                    Id = structureId,
                    TypeId = astrahus,
                    SystemId = system,
                    CorporationId = scanner.CorpId,
                    State = StructureState.ShieldVulnerable,
                    StateStartedAt = f.Clock.Now,
                    DeployedAt = f.Clock.Now,
                    UnanchorAt = unanchorAt,
                    X = structurePosition.X,
                    Y = structurePosition.Y,
                    Z = structurePosition.Z,
                }
            );
            setup.Commit();
        }

        var contacts = Read(_ => true).ToDictionary(contact => contact.ItemId);
        Assert.DoesNotContain(scanner.ShipId, contacts.Keys);
        Assert.DoesNotContain(bayDrone, contacts.Keys);
        Assert.Equal(CombatProbeGroup.Ship, contacts[owner.ShipId].ScanGroup);
        Assert.Equal(departure, contacts[owner.ShipId].Position);
        Assert.Equal(CombatProbeGroup.Ship, contacts[ejected.Pilot.ShipId].ScanGroup);
        Assert.Equal(CombatProbeGroup.Drone, contacts[activeDrone].ScanGroup);
        Assert.Equal(activeDronePosition, contacts[activeDrone].Position);
        Assert.Equal(CombatProbeGroup.Fighter, contacts[fighter].ScanGroup);
        Assert.Equal(fighterPosition, contacts[fighter].Position);
        Assert.Equal(110, contacts[fighter].SignatureRadius);
        Assert.Equal(5, contacts[fighter].SensorStrength);
        Assert.Equal(CombatProbeGroup.Structure, contacts[structureId].ScanGroup);
        Assert.Equal(structurePosition, contacts[structureId].Position);

        long cloakAt = f.Clock.Now;
        using (var cloak = live.Economy.Begin(new(pilots: [owner.PilotId], ships: [ejected.Pilot.ShipId])))
        {
            GateCloakPersistence.Start(cloak, ejected.Pilot.ShipId, cloakAt);
            cloak.Commit();
        }
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(unanchorAt - f.Clock.Now));
        var moved = Assert.Single(Read(point => point.X > departure.X + 1), contact => contact.ItemId == owner.ShipId);
        Assert.Equal(boarding.Find(system, origin, owner.ShipId)!.Position, moved.Position);
        Assert.DoesNotContain(Read(_ => true), contact => contact.ItemId == structureId || contact.ItemId == ejected.Pilot.ShipId);
        f.Clock.AdvanceWallTime(TimeSpan.FromTicks(cloakAt + GateTravelRules.CloakDurationTicks - f.Clock.Now));
        Assert.Contains(Read(_ => true), contact => contact.ItemId == ejected.Pilot.ShipId);

        CombatProbeContact[] Read(Func<SpacePosition, bool> inRange)
        {
            using CatalogDbContext catalog = new(f.CatalogPath);
            return live.Economy.Inspect(world =>
                CombatProbeContacts.Read(world, catalog, system, scanner.ShipId, f.Clock.Now, inRange).ToArray()
            );
        }

        long AddDrone(EconomyTransaction setup, int type, SpacePosition position, long location, InventoryFlag flag)
        {
            long id = setup.NextItemId();
            setup.Add(
                new OwnedItem
                {
                    Id = id,
                    OwnerId = scanner.PilotId,
                    TypeId = type,
                    LocationId = location,
                    FlagId = (int)flag,
                    Singleton = true,
                    Quantity = 1,
                }
            );
            setup.Add(
                new WorldDrone
                {
                    ItemId = id,
                    PilotId = scanner.PilotId,
                    ControllerShipId = location == system ? scanner.ShipId : 0,
                    SystemId = location == system ? system : null,
                    X = position.X,
                    Y = position.Y,
                    Z = position.Z,
                    UpdatedAt = f.Clock.Now,
                }
            );
            return id;
        }
    }
}
