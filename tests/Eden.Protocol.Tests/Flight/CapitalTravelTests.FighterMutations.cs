using Eden.Data.World.Drones;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Protocol.Tests.Fixtures;
using Eden.World.Catalog;
using Eden.World.Drones;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Flight;

public sealed partial class CapitalTravelTests
{
    [Fact]
    public async Task RolledFighterSupportBonusesReachTheLaunchedSquadronAcrossCheckpoint()
    {
        const int unit = 24283;
        const int mutaplasmid = 60477;
        const int result = 60483;
        const int fighterHangarManagement = 24613;
        const DogmaAttributeId shield = (DogmaAttributeId)2335;
        const DogmaAttributeId speed = (DogmaAttributeId)2336;
        const DogmaAttributeId cycle = (DogmaAttributeId)2337;
        const DogmaAttributeId recharge = (DogmaAttributeId)2338;
        using Fixture f = new(Archon, 16274, extendCatalog: PassiveCatalogFixture.LoadExpandedMutations);
        var pilot = f.Db.Store.FindPilot(1000001)!;
        long ship = pilot.ShipId;
        long id = pilot.PilotId;
        long station = pilot.StationId;
        long fighters = f.PutInFighterBay(Templar, 2);
        using CatalogDbContext catalog = new(new WorldDatabase(f.Db.Path).CatalogPath);
        var before = f.Live.Economy.Inspect(world => DroneCatalog.Skilled(world, catalog, id, Templar, ship));
        using (var action = f.Live.Economy.Begin(new(pilots: [id])))
        {
            action.Remove(action.Positions.Find(ship)!);
            action.Commit();
        }
        f.Train(id, (fighterHangarManagement, 4));
        long donor = f.Grant(id, station, InventoryFlag.Hangar, unit, 1);
        long reagent = f.Grant(id, station, InventoryFlag.Hangar, mutaplasmid, 1);
        var mutations = f.Db.Services.GetRequiredService<IMutaplasmids>();
        var roll = mutations.Create(id, reagent, donor).Item;
        Assert.Equal(result, roll.TypeId);
        var fitting = f.Db.Services.GetRequiredService<IPilotFitting>();
        fitting.Fit(id, [roll.ItemId], station, (int)InventoryFlag.AutoFit);
        fitting.SetOnline(id, ship, roll.ItemId, true);
        f.Db.Store.SetPosition(ship, new SpacePosition(1_000_000_000, 0, 0), NullSystem);
        var deck = f.Db.Services.GetRequiredService<IPilotFighterDeck>();
        int tube = FighterDeckRules.FirstTube;
        deck.Load(id, ship, fighters, tube);
        Assert.Equal(fighters, Assert.Single(deck.Launch(id, ship, [tube], f.Clock.Now)).Squadron.SquadronId);
        ProfilesMatch();
        await f.Live.FlushAsync();
        f.Reopen(restart: true);
        ProfilesMatch();

        void ProfilesMatch()
        {
            var profile = f.Live.Economy.Inspect(world =>
                PilotDroneStore.Contact(world, catalog, world.Set<WorldDrone>().Find(fighters)!).Profile
            );
            Assert.InRange(Math.Abs(before.MaximumSpeed * roll.Attributes[speed] - profile.MaximumSpeed), 0, .002);
            Assert.Equal(before.Defense.Shield * roll.Attributes[shield], profile.Defense.Shield, 8);
            Assert.Equal(
                before.Defense.ShieldRechargeMilliseconds * roll.Attributes[recharge],
                profile.Defense.ShieldRechargeMilliseconds,
                8
            );
            Assert.Equal(before.CycleMilliseconds * roll.Attributes[cycle], profile.CycleMilliseconds, 8);
        }
    }
}
