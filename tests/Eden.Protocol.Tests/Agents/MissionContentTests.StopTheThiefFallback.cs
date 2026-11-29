using Eden.Data.World.Inventory;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Agents;

public sealed partial class MissionContentTests
{
    [Fact]
    public async Task StopTheThiefWithFullCargoRecoversReportsFromTheNamedTargetWreck()
    {
        const long pilotId = MissionFixture.PilotId;
        using var f = Create(StopTheThiefLevelTwo, 2, MissionRules.SecurityDivision, live: true);
        var mission = f.Accept(f.Request());
        Move(f, mission.SystemId, mission.Position);
        f.Missions.Arrive(mission.SystemId, mission.Position);
        long shipId = f.Context.Pilot.ShipId;
        var world = LiveWorld.Find(f.Db.Path)!;
        var fitting = f.Services.GetRequiredService<IPilotFitting>();
        double capacity = fitting.ShipAttributes(pilotId)[DogmaAttributeId.CargoCapacity];
        Assert.True(capacity > 0);
        long fillerId;
        using (var action = world.Economy.Begin(new(pilots: [pilotId], ships: [shipId])))
        {
            fillerId = InventoryPersistence.NextId(action);
            action.Add(
                new OwnedItem
                {
                    Id = fillerId,
                    OwnerId = pilotId,
                    TypeId = WreckDefinitions.StarterLootType,
                    LocationId = shipId,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = 1,
                    VolumeOverride = capacity,
                }
            );
            action.Commit();
        }

        long thief = Assert.Single(ThiefMembers(f, mission.Id), member => member.Required).Id;
        f.Kill(thief);
        var progress = Current(f);
        Assert.True(progress.CombatComplete);
        Assert.False(progress.ObjectiveComplete);
        var inventory = f.Services.GetRequiredService<IPilotInventory>();
        Assert.DoesNotContain(inventory.List(pilotId, shipId), item => item.TypeId == Reports);

        var wrecks = f.Services.GetRequiredService<IWrecks>();
        var wreck = Assert.Single(wrecks.List(mission.SystemId, f.Clock.Now), item => item.SourceId == thief);
        Move(f, mission.SystemId, wreck.Position);
        var reports = Assert.Single(wrecks.Read(pilotId, wreck.Id, f.Clock.Now).Items, item => item.TypeId == Reports);
        Assert.Equal(1, reports.Quantity);
        Assert.Throws<CargoCapacityException>(() => wrecks.Take(pilotId, shipId, wreck.Id, [reports.Id], null, f.Clock.Now));
        Assert.Equal(reports, Assert.Single(wrecks.Read(pilotId, wreck.Id, f.Clock.Now).Items, item => item.TypeId == Reports));

        using (var action = world.Economy.Begin(new(pilots: [pilotId], ships: [shipId])))
        {
            action.Remove(action.Set<OwnedItem>().Find(fillerId)!);
            action.Commit();
        }
        wrecks.Take(pilotId, shipId, wreck.Id, [reports.Id], null, f.Clock.Now);
        await AssertThiefReportsAndTurnIn(f, mission, thief, shipId);
    }
}
