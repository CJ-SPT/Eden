using Eden.Gameplay.Dogma;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Sovereignty;

// Build 3662168 sde/sovereigntyUpgrades, sde/types and sde/dbuffCollections.
public enum SovereigntyStabilityGenerator
{
    Gamma = 87815,
    Plasma = 87949,
    Electric = 87950,
    Exotic = 87951,
}

public enum SovereigntyStabilityBuff
{
    ShieldCapacity = 2433,
    CapacitorCapacity = 2434,
    ArmorHitPoints = 2435,
    OverloadBenefits = 2436,
    CapacitorRecharge = 2437,
    TargetingAndDirectionalRange = 2438,
    ScanResolution = 2439,
    WarpSpeed = 2440,
    LocalShieldBoost = 2441,
    LocalArmorRepair = 2442,
}

public sealed record SovereigntyStabilityEffect(long HubId, SovereigntyStabilityGenerator Generator);

public interface ISovereigntyStability
{
    SovereigntyStabilityEffect? Read(int systemId);
}

public static class SovereigntyStabilityRules
{
    public const double ElectricDirectionalRangeMultiplier = 1.25;
    private const double LocalRepairBonus = 5;

    private static readonly DogmaAttributeId[] s_overloadAttributes =
    [
        DogmaAttributeId.OverloadActivationDurationBonus,
        DogmaAttributeId.OverloadRateOfFireBonus,
        DogmaAttributeId.OverloadDurationBonus,
        DogmaAttributeId.OverloadHardeningBonus,
        DogmaAttributeId.OverloadDamageBonus,
        DogmaAttributeId.OverloadRangeBonus,
        DogmaAttributeId.OverloadSpeedBonus,
        DogmaAttributeId.OverloadEcmBonus,
        DogmaAttributeId.OverloadEccmBonus,
        DogmaAttributeId.OverloadArmorRepairBonus,
        DogmaAttributeId.OverloadShieldBoostBonus,
        DogmaAttributeId.OverloadTrackingBonus,
        DogmaAttributeId.OverloadSensorBonus,
        DogmaAttributeId.OverloadPainterBonus,
    ];

    public static IReadOnlyList<SovereigntyStabilityBuff> Effects(SovereigntyStabilityGenerator generator) =>
        generator switch
        {
            SovereigntyStabilityGenerator.Gamma =>
            [
                SovereigntyStabilityBuff.ShieldCapacity,
                SovereigntyStabilityBuff.CapacitorCapacity,
                SovereigntyStabilityBuff.LocalShieldBoost,
            ],
            SovereigntyStabilityGenerator.Plasma =>
            [
                SovereigntyStabilityBuff.ArmorHitPoints,
                SovereigntyStabilityBuff.OverloadBenefits,
                SovereigntyStabilityBuff.LocalArmorRepair,
            ],
            SovereigntyStabilityGenerator.Electric =>
            [
                SovereigntyStabilityBuff.CapacitorRecharge,
                SovereigntyStabilityBuff.TargetingAndDirectionalRange,
            ],
            SovereigntyStabilityGenerator.Exotic => [SovereigntyStabilityBuff.ScanResolution, SovereigntyStabilityBuff.WarpSpeed],
            _ => [],
        };

    public static IReadOnlyList<DogmaModifier> ShipModifiers(SovereigntyStabilityGenerator generator, long ship) =>
        generator switch
        {
            SovereigntyStabilityGenerator.Gamma =>
            [
                Percent(ship, DogmaAttributeId.ShieldCapacity, 5),
                Percent(ship, DogmaAttributeId.CapacitorCapacity, 10),
            ],
            SovereigntyStabilityGenerator.Plasma => [Percent(ship, DogmaAttributeId.ArmorHitPoints, 5)],
            SovereigntyStabilityGenerator.Electric =>
            [
                Percent(ship, DogmaAttributeId.CapacitorRechargeTime, -25),
                Percent(ship, DogmaAttributeId.MaxTargetRange, 25),
                Percent(ship, DogmaAttributeId.MaxDirectionalScanRange, (ElectricDirectionalRangeMultiplier - 1) * 100),
            ],
            SovereigntyStabilityGenerator.Exotic =>
            [
                Percent(ship, DogmaAttributeId.ScanResolution, 25),
                new(ship, DogmaAttributeId.WarpSpeedMultiplier, DogmaOperation.Add, new DogmaValue.Constant(2), true),
            ],
            _ => [],
        };

    public static IEnumerable<DogmaModifier> ModuleModifiers(
        SovereigntyStabilityGenerator generator,
        long module,
        IReadOnlySet<int> requiredSkills,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes
    )
    {
        // These are the native location-required-skill selectors for local subcapital and capital repair.
        // A module matching both selectors receives the bonus once.
        if (
            generator == SovereigntyStabilityGenerator.Gamma
            && (
                requiredSkills.Contains((int)HullBonusSkill.ShieldOperation)
                || requiredSkills.Contains((int)HullBonusSkill.CapitalShieldOperation)
            )
            && attributes.ContainsKey(DogmaAttributeId.ShieldBonus)
        )
        {
            yield return Percent(module, DogmaAttributeId.ShieldBonus, LocalRepairBonus);
        }
        if (generator == SovereigntyStabilityGenerator.Plasma)
        {
            if (
                (
                    requiredSkills.Contains((int)HullBonusSkill.RepairSystems)
                    || requiredSkills.Contains((int)HullBonusSkill.CapitalRepairSystems)
                ) && attributes.ContainsKey(DogmaAttributeId.ArmorRepairAmount)
            )
            {
                yield return Percent(module, DogmaAttributeId.ArmorRepairAmount, LocalRepairBonus);
            }
            foreach (var attribute in s_overloadAttributes)
            {
                if (attributes.ContainsKey(attribute))
                {
                    yield return Percent(module, attribute, 10);
                }
            }
        }
    }

    private static DogmaModifier Percent(long id, DogmaAttributeId attribute, double value) =>
        new(id, attribute, DogmaOperation.PostPercent, new DogmaValue.Constant(value), true);
}
