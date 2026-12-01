using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Protocol.Tests.Persistence;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;
using Fixture = Eden.Protocol.Tests.Persistence.PassiveFittingTests.Fixture;

namespace Eden.Protocol.Tests.Propulsion;

public sealed class CapitalPropulsionMutationTests
{
    [Theory]
    [InlineData(41236, 56275, 56305, DogmaEffect.Afterburner)]
    [InlineData(41249, 56278, 56306, DogmaEffect.Microwarpdrive)]
    public void CapitalMutationsRejectSubcapitalFitsAndPayForTheRolledDrive(
        int sourceType,
        int mutatorType,
        int resultType,
        DogmaEffect effect
    )
    {
        using Fixture f = new();
        const int phoenix = 19726;
        PassiveCatalogFixture.LoadCapitalTravel(f.CatalogPath);
        PassiveCatalogFixture.LoadActiveTiers(
            f.CatalogPath,
            Enum.GetValues<NavigationSkill>().Select(skill => (int)skill).Concat([sourceType, resultType]).ToHashSet()
        );
        PassiveCatalogFixture.LoadCapitalPropulsionMutations(f.CatalogPath);
        SmallHullTests.TrainCatalog(f);
        long source = f.Grant(sourceType);
        long mutator = f.Grant(mutatorType);
        long package = f.Grant(phoenix);
        long original = f.ShipId;
        long station = f.StationId;
        using LiveWorld live = new(new WorldDatabase(f.Db.Path), f.Clock, combatObjects: false, simulationObjects: false);
        using CatalogDbContext catalog = new(f.CatalogPath);
        Assert.NotNull(FittingCatalog.Definition(catalog, sourceType));
        Assert.NotNull(FittingCatalog.Definition(catalog, resultType));
        var mutations = f.Db.Services.GetRequiredService<IMutaplasmids>();
        var mutation = mutations.Create(f.PilotId, mutator, source).Item;
        Assert.Equal(resultType, mutation.TypeId);
        Assert.Throws<InvalidDataException>(() => f.Fitting.Fit(f.PilotId, [mutation.ItemId], station, (int)InventoryFlag.AutoFit));
        Assert.Contains(
            f.Inventory.List(f.PilotId, station),
            item => item.Id == mutation.ItemId && item.FlagId == (int)InventoryFlag.Hangar
        );
        Assert.Equal(mutation.Attributes, mutations.Read(mutation.ItemId)!.Attributes);
        var fleet = f.Db.Services.GetRequiredService<IPilotFleet>();
        long ship = Assert.Single(fleet.Assemble(f.PilotId, [package], null).ShipIds);
        fleet.Board(f.PilotId, ship, original);
        f.Fitting.Fit(f.PilotId, [mutation.ItemId], station, (int)InventoryFlag.AutoFit);
        f.Fitting.SetOnline(f.PilotId, ship, mutation.ItemId, true);
        var fitted = Assert.Single(f.Inventory.List(f.PilotId, ship), item => item.Id == mutation.ItemId);
        var propulsion = f.Db.Services.GetRequiredService<IPilotPropulsion>();
        var attributes = propulsion.ModuleAttributes(f.PilotId, fitted);
        var resources = f.Db.Services.GetRequiredService<IPilotShipResources>();
        f.Db.Store.SetPosition(ship, new SpacePosition(120_000_000, 0, 0), 30000142);
        var baseline = resources.Read(f.PilotId, ship, f.Clock.Now);
        var paid = propulsion.Activate(f.PilotId, mutation.ItemId, f.Clock.Now, effect);
        Assert.Equal(500_000_000, paid.Module.MassAddition);
        Assert.Equal(1_500_000_000, paid.Module.Thrust);
        Assert.Equal(attributes[DogmaAttributeId.SpeedFactor], paid.Module.SpeedFactor);
        Assert.Equal(attributes[DogmaAttributeId.Duration], paid.Module.DurationMilliseconds);
        Assert.Equal(baseline.Capacitor - attributes[DogmaAttributeId.CapacitorNeed], paid.Capacitor, 8);
        double signature = baseline.Attributes[DogmaAttributeId.SignatureRadius];
        if (effect == DogmaEffect.Microwarpdrive)
        {
            signature *= 1 + mutation.Attributes[DogmaAttributeId.SignatureRadiusBonus] / PropulsionDefinitions.Percent;
        }
        Assert.Equal(signature, paid.SignatureRadius, 8);
    }
}
