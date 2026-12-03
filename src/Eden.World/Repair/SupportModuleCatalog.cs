using Eden.Data.Catalog;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Repair;

internal static class SupportModuleCatalog
{
    private const int AbyssalMetaGroup = 15;
    private const int OverloadPhase = 5;
    private const int ExpectedEffectCount = 4;

    private static readonly CatalogTypeRule s_support = new(typeof(SupportModuleCatalog).FullName!, ValidateSupport);

    internal static bool Supported(CatalogDbContext catalog, int typeId, int group) => s_support.Supports(catalog, typeId, group);

    private static bool ValidateSupport(CatalogDbContext catalog, int typeId, int group)
    {
        if (SupportModuleDefinitions.Effect(group, typeId) is not { } active)
        {
            return false;
        }
        var type = catalog.Read(CatalogData.Client.Types, (long)typeId);
        var attributes = PilotFittingStore.ReadAttributes(catalog, typeId);
        if (type?.Published != 1 || type.MetaGroupID == AbyssalMetaGroup || FittingCatalog.DefaultEffect(catalog, typeId) != active)
        {
            return false;
        }
        var effects = PassiveCatalog.Effects(catalog, typeId);
        if (SupportModuleDefinitions.HighSlotGroup(group))
        {
            int count = active switch
            {
                DogmaEffect.NetworkedSensorArray => 19,
                DogmaEffect.IntegratedSensorArray => 18,
                _ => 6,
            };
            return InventoryDefinitions.RequiresSpecificShip(attributes)
                && attributes.GetValueOrDefault(DogmaAttributeId.Duration) > 0
                && attributes.GetValueOrDefault(DogmaAttributeId.CapacitorNeed) > 0
                && FittingCatalog.Effects(catalog, typeId).SetEquals([DogmaEffect.HighPower, DogmaEffect.Online, active])
                && effects.Count == 3
                && effects.Any(e =>
                    e.EffectID == (int)active
                    && e.EffectCategory == (int)PassiveEffectPhase.Active
                    && e.DurationAttributeID == (int)DogmaAttributeId.Duration
                    && e.DischargeAttributeID == (int)DogmaAttributeId.CapacitorNeed
                    && e.ModifierInfo is { } modifiers
                    && modifiers.Length == count
                    && modifiers.All(m => Parse(m, group) is not null)
                );
        }
        if (
            InventoryDefinitions.RequiresSpecificShip(attributes)
            || attributes.GetValueOrDefault(DogmaAttributeId.ChargeGroup1) != SupportModuleDefinitions.ScriptGroup(group)
            || attributes.GetValueOrDefault(DogmaAttributeId.ChargeSize) != SupportModuleDefinitions.ScriptChargeSize
        )
        {
            return false;
        }
        int modifierCount =
            group == SupportModuleDefinitions.SensorBoosterGroup ? 6
            : group == SupportModuleDefinitions.TrackingComputerGroup ? 3
            : group == SupportModuleDefinitions.OmnidirectionalTrackingLinkGroup ? 13
            : 4;
        return effects.Count == ExpectedEffectCount
            && effects.Count == FittingCatalog.Effects(catalog, typeId).Count
            && effects.Any(e => e.EffectID == (int)DogmaEffect.MediumPower)
            && effects.Any(e => e.EffectID == (int)DogmaEffect.Online)
            && effects.Any(e =>
                e.EffectID == (int)active
                && e.EffectCategory == (int)PassiveEffectPhase.Active
                && e.DurationAttributeID == (int)DogmaAttributeId.Duration
                && e.DischargeAttributeID == (int)DogmaAttributeId.CapacitorNeed
                && e.IsWarpSafe == 1
                && e.ModifierInfo?.Length == modifierCount
            )
            && effects.All(e =>
                e.EffectID is (int)DogmaEffect.MediumPower or (int)DogmaEffect.Online
                || e.EffectCategory == OverloadPhase
                || e.EffectID == (int)active
                    && (e.ModifierInfo ?? []).All(m => PassiveCatalog.Parse(m, (int)PassiveEffectPhase.Active) is not null)
            );
    }

    internal static IReadOnlyList<PassiveModifier> Modifiers(CatalogDbContext catalog, int typeId, int group) =>
        PassiveCatalog
            .Effects(catalog, typeId)
            .Where(e => e.EffectID == (int?)SupportModuleDefinitions.Effect(group, typeId))
            .SelectMany(e =>
                (e.ModifierInfo ?? []).Select(m =>
                    Parse(m, group) ?? throw new InvalidDataException("Unsupported support module modifier.")
                )
            )
            .ToArray();

    private static PassiveModifier? Parse(ClientDogmaeffectsModifierInfoItem modifier, int group) =>
        // Explicit capital programs contain fighter owner selectors and the target range assignment.
        PassiveCatalog.Parse(modifier, (int)PassiveEffectPhase.Active, rig: group == SupportModuleDefinitions.CapitalSensorArrayGroup);
}
