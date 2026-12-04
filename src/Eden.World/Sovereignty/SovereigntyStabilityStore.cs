using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Sovereignty;

[Injectable(InjectionType.Singleton)]
internal sealed class SovereigntyStabilityStore(WorldDatabase database) : ISovereigntyStability
{
    public SovereigntyStabilityEffect? Read(int systemId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        return live.Reads is { } reads ? reads.Stability(systemId, Load) : Load();

        SovereigntyStabilityEffect? Load() => live.Economy.Inspect(world => At(world, systemId));
    }

    internal static SovereigntyStabilityEffect? At(WorldAction world, int? system) =>
        system is int id && world.Set<SavedSovereigntyClaim>().Find(id) is { } claim && ActiveUpgrade(world, claim.HubId) is { } generator
            ? new(claim.HubId, generator)
            : null;

    private static SovereigntyStabilityGenerator? ActiveUpgrade(WorldAction world, long hubId)
    {
        foreach (var upgrade in world.Filter<SavedSovereigntyUpgrade>(row => row.HubId == hubId))
        {
            if (Online(upgrade) is { } generator)
            {
                return generator;
            }
        }
        return null;
    }

    internal static SovereigntyStabilityGenerator? Online(SavedSovereigntyUpgrade? row) =>
        row is { PowerState: SovereigntyUpgradePower.Online } && Enum.IsDefined((SovereigntyStabilityGenerator)row.TypeId)
            ? (SovereigntyStabilityGenerator)row.TypeId
            : null;

    internal static void AddModifiers(
        WorldAction world,
        CatalogDbContext catalog,
        Ship ship,
        IReadOnlyList<FittingLocation> modules,
        Func<FittingLocation, IReadOnlyDictionary<DogmaAttributeId, double>> moduleAttributes,
        List<DogmaModifier> modifiers
    )
    {
        if (
            ship.Position is not { } position
            || At(world, position.SystemId ?? catalog.FindStation(ship.StationId)?.SolarSystemId)?.Generator is not { } generator
        )
        {
            return;
        }
        modifiers.AddRange(SovereigntyStabilityRules.ShipModifiers(generator, ship.Id));
        if (generator is SovereigntyStabilityGenerator.Gamma or SovereigntyStabilityGenerator.Plasma)
        {
            foreach (var module in modules)
            {
                modifiers.AddRange(
                    SovereigntyStabilityRules.ModuleModifiers(generator, module.Item.Id, module.RequiredSkills, moduleAttributes(module))
                );
            }
        }
    }
}
