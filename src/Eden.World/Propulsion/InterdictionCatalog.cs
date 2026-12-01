using Eden.Data.Catalog;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.World.Catalog;
using Eden.World.Fittings;

namespace Eden.World.Propulsion;

internal static class InterdictionCatalog
{
    // Build 3662168 launcher overload dogma effect.
    private const DogmaEffect OnlineScanResolution = (DogmaEffect)2645;
    private const DogmaEffect OnlineTargetRange = (DogmaEffect)2646;
    private const DogmaEffect OnlineDroneBandwidth = (DogmaEffect)8123;
    private const DogmaEffect OverloadRate = (DogmaEffect)3001;
    private const DogmaEffect FieldDurationOverload = (DogmaEffect)3002;
    private const DogmaEffect FieldScriptCapacitor = (DogmaEffect)3615;
    private const DogmaEffect FieldScriptRange = (DogmaEffect)4894;

    internal static bool Module(CatalogDbContext catalog, int type)
    {
        var item = catalog.FittingType(type);
        if (catalog.Read(CatalogData.Client.Types, (long)type)?.Published != 1 || item?.GroupId != InterdictionRules.LauncherGroup)
        {
            return false;
        }
        var attributes = catalog.FittingAttributes(type);
        return FittingCatalog.DefaultEffect(catalog, type) == DogmaEffect.UseMissiles
            && FittingCatalog
                .Effects(catalog, type)
                .SetEquals([DogmaEffect.HighPower, DogmaEffect.Online, DogmaEffect.UseMissiles, OverloadRate])
            && attributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime) > 0
            && attributes.GetValueOrDefault(DogmaAttributeId.ChargeGroup1) == InterdictionRules.ProbeGroup;
    }

    private static readonly CatalogDefinition<bool> s_nullifiers = new("interdiction-nullifier", LoadNullifier);

    internal static bool Nullifier(CatalogDbContext catalog, int type) => catalog.Definition(s_nullifiers, type);

    private static bool LoadNullifier(CatalogDbContext catalog, int type)
    {
        if (
            catalog.FittingType(type)?.GroupId != InterdictionRules.NullifierGroup
            || catalog.Read(CatalogData.Client.Types, (long)type)?.Published != 1
            || FittingCatalog.DefaultEffect(catalog, type) != DogmaEffect.InterdictionNullifier
        )
        {
            return false;
        }
        var effects = PassiveCatalog.Effects(catalog, type);
        var active = effects.SingleOrDefault(effect => effect.EffectID == (int)DogmaEffect.InterdictionNullifier);
        return FittingCatalog
                .Effects(catalog, type)
                .SetEquals([
                    DogmaEffect.HighPower,
                    DogmaEffect.Online,
                    OnlineScanResolution,
                    OnlineTargetRange,
                    DogmaEffect.InterdictionNullifier,
                    OnlineDroneBandwidth,
                ])
            && active?.DurationAttributeID == (int)DogmaAttributeId.SignatureSuppressionDuration
            && active.DischargeAttributeID == (int)DogmaAttributeId.CapacitorNeed
            && active.IsWarpSafe == 1
            && active.ModifierInfo
                is [
                    {
                        Domain: "shipID",
                        Func: "ItemModifier",
                        Operation: (int)DogmaOperation.PreAssignment,
                        ModifiedAttributeID: (int)DogmaAttributeId.WarpBubbleImmune,
                        ModifyingAttributeID: (int)DogmaAttributeId.WarpBubbleImmuneBonus
                    },
                ]
            && catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.WarpBubbleImmuneBonus) == 1
            && effects
                .Where(effect => effect.EffectCategory == (int)PassiveEffectPhase.Online)
                .All(effect =>
                    effect.ModifierInfo is { Length: > 0 }
                    && effect.ModifierInfo.Value.All(modifier => PassiveCatalog.Parse(modifier, effect.EffectCategory!.Value) is not null)
                );
    }

    internal static IReadOnlyList<PassiveModifier> NullifierOnlineModifiers(CatalogDbContext catalog, int type) =>
        PassiveCatalog
            .Effects(catalog, type)
            .Where(effect => effect.EffectCategory == (int)PassiveEffectPhase.Online)
            .SelectMany(effect =>
                effect.ModifierInfo!.Value.Select(modifier => PassiveCatalog.Parse(modifier, effect.EffectCategory!.Value)!)
            )
            .ToArray();

    internal static bool Generator(CatalogDbContext catalog, int type) =>
        catalog.FittingType(type)?.GroupId == InterdictionRules.GeneratorGroup
        && catalog.Read(CatalogData.Client.Types, (long)type)?.Published == 1
        && FittingCatalog.DefaultEffect(catalog, type) == DogmaEffect.WarpDisruptSphere
        && FittingCatalog
            .Effects(catalog, type)
            .SetEquals([
                DogmaEffect.HighPower,
                DogmaEffect.Online,
                FieldDurationOverload,
                DogmaEffect.WarpDisruptSphere,
                FieldScriptCapacitor,
                FieldScriptRange,
            ])
        && catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.WarpScrambleRange) > 0
        && catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.Duration) > 0;

    internal static bool Script(CatalogDbContext catalog, int type, int group) =>
        group == InterdictionRules.ScriptGroup
        && type is InterdictionRules.FocusedDisruptionScript or InterdictionRules.FocusedScramblingScript
        && catalog.Read(CatalogData.Client.Types, (long)type)?.Published == 1
        && FittingCatalog.DefaultEffect(catalog, type) is { } effect
        && InterdictionRules.Focused(effect)
        && PassiveCatalog
            .Effects(catalog, type)
            .Where(effect => effect.EffectCategory == (int)PassiveEffectPhase.Fitted)
            .All(effect =>
                effect.ModifierInfo is { Length: > 0 }
                && effect.ModifierInfo.Value.All(modifier =>
                    modifier.Domain == "otherID"
                    && modifier.Func == "ItemModifier"
                    && modifier.Operation is (int)DogmaOperation.PostPercent or (int)DogmaOperation.PostAssignment
                )
            );

    internal static bool Probe(CatalogDbContext catalog, int type, int group) =>
        group is InterdictionRules.ProbeGroup or InterdictionRules.WebificationProbeGroup
        && catalog.Read(CatalogData.Client.Types, (long)type)?.Published == 1
        && (
            group switch
            {
                InterdictionRules.ProbeGroup => catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.WarpScrambleRange) > 0
                    && catalog.FittingAttributes(type).GetValueOrDefault(DogmaAttributeId.MissileFlightTime) > 0,
                InterdictionRules.WebificationProbeGroup => type == InterdictionRules.WebificationProbe
                    && Webification(catalog) is not null,
                _ => false,
            }
        );

    internal sealed record WebificationProfile(double Fuse, double Radius, double Duration, double SpeedFactor);

    internal static WebificationProfile? Webification(CatalogDbContext catalog)
    {
        var attributes = catalog.FittingAttributes(InterdictionRules.WebificationProbe);
        double fuse = attributes.GetValueOrDefault(DogmaAttributeId.DoomsdayWarningDuration);
        double range = attributes.GetValueOrDefault(DogmaAttributeId.DoomsdayAreaEffectRange);
        double duration = attributes.GetValueOrDefault(DogmaAttributeId.DoomsdayAreaEffectDuration);
        double speed = attributes.GetValueOrDefault(DogmaAttributeId.SpeedFactor);
        return
            double.IsFinite(fuse)
            && fuse > 0
            && double.IsFinite(range)
            && range > 0
            && double.IsFinite(duration)
            && duration > 0
            && speed is >= -100 and < 0
            ? new(fuse, range, duration, speed)
            : null;
    }
}
