using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Tests.PilotSessions;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureFuelJettisonTests
{
    [Fact]
    public async Task BoundJettisonMovesOnlySelectedFuelIntoCorporationLoot()
    {
        using Fixture fixture = new(liveWorld: true);
        var structure = fixture.Online(MetenoxRules.StructureType);
        const int fuel = 4051;
        fixture.Structures.DepositFuel(fixture.PilotId, structure.Id, fixture.Item(fuel, 100));
        long stack = Assert.Single(fixture.Structures.Inventory(fixture.PilotId, structure.Id), item => item.TypeId == fuel).Id;
        long other = fixture.Item(34, 2);
        using (var action = new WorldActionScope(new(fixture.Db.Path), new(pilots: [fixture.PilotId])))
        {
            action.World.Ships.Find(fixture.ShipId)!.TypeId = FleetDefinitions.CapsuleType;
            action.Commit();
        }

        using CorporationTestClient owner = new(fixture.Db, 1000001);
        owner.Context.Flight.Snapshot();
        var selected = new List<object?> { stack, other, stack };
        object?[] first = ["JettisonStructureFuel", new object?[] { selected }];
        Assert.IsType<PilotCallResult.Failure>(owner.CallService("structure", "MachoBindObject", [structure.Id, first]));
        Assert.Same(PilotCallResult.None, owner.CallService("structureControl", "BoardStructure", [structure.Id]));
        Assert.IsType<BoundPilotReply>(
            Assert.IsType<PilotCallResult.Success>(owner.CallService("structure", "MachoBindObject", [structure.Id, first])).Reply
        );
        Assert.DoesNotContain(fixture.Structures.Inventory(fixture.PilotId, structure.Id), item => item.Id == stack);
        Assert.Same(PilotCallResult.None, owner.CallService("structure", "JettisonStructureFuel", [selected]));

        await LiveWorld.Find(fixture.Db.Path)!.FlushAsync();
        using WorldDbContext checkpoint = new(fixture.Db.Path);
        var can = Assert.Single(checkpoint.Set<SavedStructureLoot>());
        Assert.Equal((long)fixture.CorporationId, can.OwnerId);
        Assert.Equal(fixture.CorporationId, can.CorporationId);
        Assert.Equal(fixture.Clock.Now + JetcanRules.Lifetime, can.ExpiresAt);
        Assert.False(can.Abandoned);
        Assert.Equal(JetcanRules.TypeId, can.TypeId);
        Assert.Equal(can.Id, checkpoint.Set<OwnedItem>().Find(stack)!.LocationId);
        Assert.Equal(fixture.ShipId, checkpoint.Set<OwnedItem>().Find(other)!.LocationId);
    }
}
