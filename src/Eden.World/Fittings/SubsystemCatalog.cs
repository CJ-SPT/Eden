using System.Collections.Immutable;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;

namespace Eden.World.Fittings;

internal sealed record CatalogSubsystem(SubsystemDefinition Fitting, ImmutableArray<PassiveModifier> Modifiers);

internal static class SubsystemCatalog
{
    private static readonly CatalogDefinition<CatalogSubsystem?> s_profile = new("strategic-cruiser-subsystem", Load);

    internal static CatalogSubsystem? Read(CatalogDbContext catalog, int type) => catalog.Definition(s_profile, type);

    private static CatalogSubsystem? Load(CatalogDbContext catalog, int type)
    {
        if (
            catalog.FittingType(type) is not { CategoryId: (int)InventoryCategory.Subsystem } item
            || catalog.Read(CatalogData.Client.Types, (long)type) is not { Published: 1 }
        )
        {
            return null;
        }
        var attributes = catalog.RawFittingAttributes(type);
        int hullType = checked((int)attributes.GetValueOrDefault(StrategicCruiserRules.HullTypeAttribute));
        int slot = checked((int)attributes.GetValueOrDefault(StrategicCruiserRules.SlotAttribute));
        var effectIds = FittingCatalog.Effects(catalog, type);
        if (
            StrategicCruiserRules.Define(item.GroupId, hullType, slot) is not { } fitting
            || catalog.FittingType(hullType) is not { GroupId: (int)HullClass.StrategicCruiser }
            || !effectIds.Contains((DogmaEffect)StrategicCruiserRules.SubsystemEffect)
            || !effectIds.Contains((DogmaEffect)StrategicCruiserRules.SlotModifierEffect)
            || item.GroupId == (int)StrategicSubsystemGroup.Offensive
                && !effectIds.Contains((DogmaEffect)StrategicCruiserRules.HardpointModifierEffect)
        )
        {
            return null;
        }
        var effects = PassiveCatalog.Effects(catalog, type);
        if (effects.Count != effectIds.Count || effects.Any(effect => effect.EffectCategory != (int)PassiveEffectPhase.Fitted))
        {
            return null;
        }
        var modifiers = ImmutableArray.CreateBuilder<PassiveModifier>();
        foreach (var modifier in effects.SelectMany(effect => effect.ModifierInfo ?? []))
        {
            if (PassiveCatalog.Parse(modifier, (int)PassiveEffectPhase.Fitted, subsystem: true) is not { } parsed)
            {
                return null;
            }
            modifiers.Add(parsed);
        }
        return new(fitting, modifiers.ToImmutable());
    }
}
