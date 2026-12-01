using System.Collections.Immutable;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Flight;

internal static class TacticalStanceCatalog
{
    private static readonly CatalogDefinition<ImmutableArray<(PassiveModifier Modifier, double Value)>> s_modes = new(
        "tactical-stance",
        Load
    );

    internal static bool Supports(CatalogDbContext catalog, int hullType) =>
        TacticalStanceRules.Supports(hullType)
        && Cooldown(catalog, hullType) > 0
        && Enum.GetValues<TacticalStance>().All(stance => Modifiers(catalog, hullType, stance).Length > 0);

    internal static long Cooldown(CatalogDbContext catalog, int hullType)
    {
        double milliseconds = catalog.FittingAttributes(hullType).GetValueOrDefault(DogmaAttributeId.TacticalStanceSwitchTime);
        return milliseconds > 0 && milliseconds <= int.MaxValue && milliseconds == Math.Truncate(milliseconds)
            ? checked((long)milliseconds * TimeSpan.TicksPerMillisecond)
            : 0;
    }

    internal static ImmutableArray<(PassiveModifier Modifier, double Value)> Modifiers(
        CatalogDbContext catalog,
        int hullType,
        TacticalStance stance
    ) => TacticalStanceRules.ModifierType(hullType, stance) is int mode and > 0 ? catalog.Definition(s_modes, mode) : [];

    private static ImmutableArray<(PassiveModifier Modifier, double Value)> Load(CatalogDbContext catalog, int mode)
    {
        if (catalog.FittingType(mode)?.GroupId != TacticalStanceRules.ModifierGroup)
        {
            return [];
        }
        var attributes = catalog.FittingAttributes(mode);
        var effects = PassiveCatalog.Effects(catalog, mode);
        if (effects.Count != FittingCatalog.Effects(catalog, mode).Count)
        {
            return [];
        }
        var result = ImmutableArray.CreateBuilder<(PassiveModifier, double)>();
        foreach (var effect in effects)
        {
            if (effect.EffectCategory != (int)PassiveEffectPhase.Fitted || effect.ModifierInfo is not { Length: > 0 } modifiers)
            {
                return [];
            }
            foreach (var source in modifiers)
            {
                if (
                    source.Operation is not ((int)DogmaOperation.PostDivide or (int)DogmaOperation.PostPercent)
                    || PassiveCatalog.Parse(source, effect.EffectCategory.Value, tacticalStance: true) is not { } modifier
                )
                {
                    return [];
                }
                double raw = attributes.TryGetValue(modifier.SourceAttribute, out double value)
                    ? value
                    : catalog.Read(CatalogData.Client.Dogmaattributes, (long)modifier.SourceAttribute)?.DefaultValue ?? double.NaN;
                if (!double.IsFinite(raw) || modifier.Operation == DogmaOperation.PostDivide && raw <= 0)
                {
                    return [];
                }
                result.Add((modifier, raw));
            }
        }
        return result.ToImmutable();
    }
}
