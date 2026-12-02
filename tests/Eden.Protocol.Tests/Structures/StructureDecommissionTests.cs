using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.PilotSessions;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Client = Eden.Protocol.Tests.PilotSessions.CourierServiceTests.Client;
using Fixture = Eden.Protocol.Tests.Structures.StructureTests.Fixture;

namespace Eden.Protocol.Tests.Structures;

public sealed class StructureDecommissionTests
{
    [Fact]
    public void StationManagerCannotStartOrCancelDecommissioning()
    {
        using Fixture fixture = new(liveWorld: true);
        var structure = fixture.Online();
        long manager = fixture.Db.Store.FindPilot(1000002)!.PilotId;
        using (var world = LiveWorld.Find(fixture.Db.Path)!.Economy.Begin(new(pilots: [manager])))
        {
            world.Pilots.Find(manager)!.CorporationId = fixture.CorporationId;
            world.Commit();
        }
        fixture
            .Db.Services.GetRequiredService<ICorporationRoles>()
            .UpdateMembers(
                fixture.PilotId,
                [
                    new(
                        manager,
                        null,
                        null,
                        null,
                        new((long)CorporationRole.StationManager, null, null, null, null, null, null, null),
                        null,
                        null
                    ),
                ]
            );
        var renamed = fixture.Structures.Rename(manager, structure.Id, "Station Manager");
        Assert.Equal("Station Manager", renamed.Structure.Name);
        Assert.Throws<InvalidDataException>(() => fixture.Structures.Unanchor(manager, structure.Id));
        fixture.Structures.Unanchor(fixture.PilotId, structure.Id);
        Assert.Throws<InvalidDataException>(() => fixture.Structures.Unanchor(manager, structure.Id, cancel: true));
        Assert.NotNull(fixture.Structures.Read(fixture.PilotId, structure.Id)!.UnanchorAt);
    }

    [Theory]
    [InlineData("Scoop", InventoryFlag.Cargo, DogmaAttributeId.CargoCapacity)]
    [InlineData("ScoopToFleetHangar", InventoryFlag.FleetHangar, DogmaAttributeId.FleetHangarCapacity)]
    [InlineData("ScoopToInfrastructureHold", InventoryFlag.InfrastructureHold, DogmaAttributeId.SpecialColonyResourcesHoldCapacity)]
    public async Task UnanchoringEjectsFittingsAndAnyPilotCanScoopTheHull(
        string method,
        InventoryFlag hold,
        DogmaAttributeId capacityAttribute
    )
    {
        using Fixture fixture = new(liveWorld: true);
        using (CatalogDbContext catalog = new(new WorldDatabase(fixture.Db.Path).CatalogPath, writable: true))
        {
            int attribute = (int)capacityAttribute;
            catalog.Database.ExecuteSql(
                $"INSERT OR IGNORE INTO DogmaAttribute(Id,Name) VALUES ({attribute},{capacityAttribute.ToString()})"
            );
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES (601,{attribute},1000000)");
            if (hold == InventoryFlag.Cargo)
            {
                catalog.Database.ExecuteSqlRaw("UPDATE ItemType SET Capacity=1000000 WHERE Id=601");
            }
        }
        var structure = fixture.Online(35825);
        long service = fixture.Item(35878);
        fixture.Structures.FitService(fixture.PilotId, structure.Id, service, StructureRules.FirstServiceSlot);
        fixture.Db.Services.GetRequiredService<IStationDocking>().Dock(fixture.PilotId, fixture.ShipId, structure.Id);
        const int rig = 37150;
        var fitting = fixture.Db.Services.GetRequiredService<IPilotStructureFitting>();
        fitting.Fit(fixture.PilotId, structure.Id, [new(fixture.Item(rig))]);
        long deadline = fixture.Structures.Unanchor(fixture.PilotId, structure.Id).Structure.UnanchorAt!.Value;
        fixture.Clock.AdvanceWallTime(TimeSpan.FromTicks(deadline - fixture.Clock.Now));
        var unanchored = fixture.Structures.Read(fixture.PilotId, structure.Id)!;
        Assert.Equal(StructureState.Unanchored, unanchored.State);
        Assert.False(unanchored.HasCore);
        Assert.Empty(unanchored.Modules);

        var live = LiveWorld.Find(fixture.Db.Path)!;
        long container = live.Economy.Inspect(world =>
            Assert.Single(world.Filter<SavedStructureLoot>(row => row.StructureId == structure.Id)).Id
        );
        Assert.Equal(
            new[] { 35878, structure.Profile.CoreTypeId!.Value }.Order(),
            live.Economy.Inspect(world =>
                world.Filter<OwnedItem>(item => item.LocationId == container).Select(item => item.TypeId).Order().ToArray()
            )
        );

        const int visitorAccount = 1000002;
        var visitor = fixture.Db.Store.FindPilot(visitorAccount)!;
        Assert.NotEqual(fixture.CorporationId, visitor.CorpId);
        fixture.Db.Store.SetPosition(visitor.ShipId, Fixture.Point, Fixture.SystemId);
        using Client native = new(fixture.Db, fixture.Clock, visitorAccount);
        native.Refresh();
        native.Context.Flight.Snapshot();
        if (hold != InventoryFlag.Cargo)
        {
            var capacity = Assert.IsType<PilotCallResult.NamedFailure>(native.Call("Scoop", [structure.Id], "ship"));
            Assert.Equal("NotEnoughCargoSpace", capacity.Name);
            Assert.NotNull(fixture.Structures.Read(visitor.PilotId, structure.Id));
        }
        Assert.Equal(PilotCallResult.None, native.Call(method, [structure.Id], "ship"));
        Assert.Null(fixture.Structures.Read(visitor.PilotId, structure.Id));
        Assert.Equal(
            (1, (int)hold),
            live.Economy.Inspect(world =>
            {
                var hull = Assert.Single(
                    world.Filter<OwnedItem>(item =>
                        item.OwnerId == visitor.PilotId && item.LocationId == visitor.ShipId && item.TypeId == structure.Profile.TypeId
                    )
                );
                return (hull.Quantity, hull.FlagId);
            })
        );
        await live.FlushAsync();
        using WorldDbContext saved = new(fixture.Db.Path);
        Assert.Null(saved.Set<SavedStructure>().Find(structure.Id));
        Assert.NotNull(saved.Set<SavedStructureLoot>().Find(container));
    }
}
