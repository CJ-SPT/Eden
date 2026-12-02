using Eden.Gameplay.Dogma;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;

namespace Eden.World.Structures;

internal static class MetenoxCatalog
{
    private const int OutputBayCapacity = 5693;
    private static readonly CatalogDefinition<MetenoxSettings> s_settings = new("metenox-settings", Load);

    internal sealed record MetenoxSettings(long Interval, int GasPerCycle, decimal Efficiency, double Capacity);

    internal static MetenoxSettings Settings(CatalogDbContext catalog) => catalog.Definition(s_settings, MetenoxRules.StructureType);

    private static MetenoxSettings Load(CatalogDbContext catalog, int typeId)
    {
        var row = catalog.Read(CatalogData.Sde.MetenoxMoonDrill, (long)typeId);
        double capacity = catalog.FittingAttributes(typeId).GetValueOrDefault((DogmaAttributeId)OutputBayCapacity);
        if (
            row
                is not {
                    MiningCycleTime: > 0 and var seconds,
                    ReagentsConsumedPerCycle: > 0 and <= int.MaxValue and var gas,
                    MiningEfficiency: > 0 and <= 1 and var efficiency
                }
            || !double.IsFinite(capacity)
            || capacity <= 0
        )
        {
            throw new InvalidDataException("The catalog has an invalid Metenox harvesting profile.");
        }
        return new(checked(seconds * TimeSpan.TicksPerSecond), (int)gas, (decimal)efficiency, capacity);
    }

    internal static IReadOnlyDictionary<int, int> CycleOutput(CatalogDbContext catalog, int systemId, int moonId)
    {
        var settings = Settings(catalog);
        var exact = new SortedDictionary<int, decimal>();
        foreach (var share in MoonMiningCatalog.Composition(catalog, systemId, moonId))
        {
            var ore = catalog.Read(CatalogData.Client.Types, (long)share.TypeId);
            var materials = catalog.Read(CatalogData.Client.Typematerials, (long)share.TypeId)?.Materials;
            if (
                ore is not { Volume: > 0 and var volume, PortionSize: > 0 and var portion }
                || !double.IsFinite(volume)
                || materials is null
            )
            {
                throw new InvalidDataException("The catalog lacks a moon ore's reprocessing data.");
            }
            decimal batches = (decimal)share.Percentage * MoonMiningRules.CubicMetersPerHour / 100 / (decimal)volume / portion;
            foreach (var material in materials.Value)
            {
                if (material.MaterialTypeID is > 0 and <= int.MaxValue and var rawType && material.Quantity is > 0 and var quantity)
                {
                    int type = (int)rawType;
                    if (catalog.RequireItem(type).GroupId == MetenoxRules.MoonMaterialGroup)
                    {
                        exact[type] = exact.GetValueOrDefault(type) + batches * quantity * settings.Efficiency;
                    }
                }
            }
        }
        return exact.Where(row => row.Value >= 1).ToDictionary(row => row.Key, row => checked((int)row.Value));
    }
}
