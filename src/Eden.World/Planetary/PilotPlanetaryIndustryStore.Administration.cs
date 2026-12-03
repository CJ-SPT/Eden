using Eden.Gameplay.Planetary;
using Eden.World.Catalog;
using Eden.World.Runtime;

namespace Eden.World.Planetary;

internal sealed partial class PilotPlanetaryIndustryStore
{
    private LiveWorld AdministrationWorld =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Planetary administration requires a running world.");

    public bool ConvertCommandCenter(long pilotId, int planetId, long pinId) =>
        AdministrationWorld.Run(() =>
            Write(
                pilotId,
                (world, catalog, _) =>
                {
                    var saved = Require(world, pilotId, planetId);
                    var original = ReadState(saved);
                    if (original.OwnerId != pilotId)
                    {
                        throw new InvalidDataException("The saved colony belongs to a different pilot.");
                    }
                    var converted = PlanetaryRules.ConvertCommandCenter(
                        original,
                        PlanetaryCatalogReader.Planet(catalog, planetId),
                        PlanetaryCatalogReader.Read(catalog),
                        pinId,
                        database.Settings.PlanetaryIndustry
                    );
                    if (ReferenceEquals(original, converted))
                    {
                        return false;
                    }
                    Save(saved, converted);
                    return true;
                }
            )
        );

    public void AddCommodity(long pilotId, int planetId, long pinId, PlanetaryCommodity commodity)
    {
        var live = AdministrationWorld;
        live.Run(() =>
            Write(
                pilotId,
                (world, catalog, now) =>
                {
                    var saved = Require(world, pilotId, planetId);
                    var definitions = PlanetaryCatalogReader.Read(catalog);
                    var policy = database.Settings.PlanetaryIndustry;
                    var before = Advance(saved, definitions, now);
                    var changed = PlanetarySimulation.Deposit(before, definitions, pinId, [commodity], policy);
                    Save(saved, PlanetarySimulation.Advance(changed, definitions, now, policy));
                    return true;
                }
            )
        );
    }

    public IReadOnlyDictionary<int, PlanetaryDistributionSample> LocalDistribution(int planetId, double latitude, double longitude)
    {
        PlanetaryRules.Coordinates(latitude, longitude);
        using CatalogDbContext catalog = new(database.CatalogPath);
        var planet = PlanetaryCatalogReader.Planet(catalog, planetId);
        var samples = AdministrationWorld.Economy.Inspect(world => ResourceExtractions(world, planetId));
        long now = Now;
        return PlanetaryResources
            .Types(planet.TypeId)
            .ToDictionary(type => type, type => PlanetaryResources.LocalDistribution(planet, type, latitude, longitude, now, samples));
    }

    public IReadOnlyList<PlanetaryDepletionSample> SimulateDepletion(
        int planetId,
        int typeId,
        long duration,
        IReadOnlyList<PlanetaryDepletionPoint> points
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var planet = PlanetaryCatalogReader.Planet(catalog, planetId);
        var (now, samples) = AdministrationWorld.Economy.Inspect(world => (Now, ResourceExtractions(world, planetId)));
        return PlanetaryResources.SimulateDepletion(planet, typeId, now, duration, samples, points);
    }

    public void ForceInstallProgram(long pilotId, int planetId, long pinId, PlanetaryProgramDesign design)
    {
        var live = AdministrationWorld;
        live.Run(() =>
            Write(
                pilotId,
                (world, catalog, now) =>
                {
                    var planet = PlanetaryCatalogReader.Planet(catalog, planetId);
                    var definitions = PlanetaryCatalogReader.Read(catalog);
                    var saved = Require(world, pilotId, planetId);
                    var before = Advance(saved, definitions, now);
                    var after = PlanetaryRules.ForceInstallProgram(
                        before,
                        planet,
                        definitions,
                        pinId,
                        design,
                        now,
                        database.Settings.PlanetaryIndustry
                    );
                    UpdateResourceExtractions(world, before, after.Pins, now);
                    Save(saved, after);
                    return true;
                }
            )
        );
    }
}
