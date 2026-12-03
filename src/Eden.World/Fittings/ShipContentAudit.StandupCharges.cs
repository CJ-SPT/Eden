using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Content;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat.Weapons;
using Eden.World.Inventory;
using Eden.World.Structures;

namespace Eden.World.Fittings;

internal static partial class ShipContentAudit
{
    // Build 3662168. Each representative defense can operate on a low-security Fortizar.
    private const int Fortizar = 35833;
    private const int StandupAnticapitalLauncher = 35921;
    private const int StandupMultiroleLauncher = 35922;
    private const int StandupGuidedBombLauncher = 35923;
    private const int StandupPointDefenseBattery = 35926;
    private const int StandupVariableSpectrumEcm = 35940;
    private const int StandupFocusedWarpDisruptor = 35949;
    private const int StandupLargeFestivalLauncher = 47303;

    private static (int TypeId, DogmaEffect Effect)? StructureChargeConsumer(HoldCargoGroup group) =>
        group switch
        {
            HoldCargoGroup.StructureAntiCapitalMissile => (StandupAnticapitalLauncher, DogmaEffect.UseMissiles),
            HoldCargoGroup.StructureAntiSubcapitalMissile => (StandupMultiroleLauncher, DogmaEffect.UseMissiles),
            HoldCargoGroup.GuidedBomb => (StandupGuidedBombLauncher, DogmaEffect.UseMissiles),
            HoldCargoGroup.StructureECMScript => (StandupVariableSpectrumEcm, DogmaEffect.StructureEcm),
            HoldCargoGroup.StructureWarpDisruptorScript => (StandupFocusedWarpDisruptor, DogmaEffect.StructureWarpDisruptor),
            HoldCargoGroup.StructureFestivalCharges => (StandupLargeFestivalLauncher, DogmaEffect.UseMissiles),
            HoldCargoGroup.StructureAreaDenialAmmunition => (StandupPointDefenseBattery, DogmaEffect.StructurePointDefense),
            _ => null,
        };

    private static bool StandupCharge(
        CatalogDbContext catalog,
        ItemType type,
        ShipContentMilestone milestone,
        List<ContentCapabilityCheck> checks,
        int moduleType,
        DogmaEffect effect
    )
    {
        const long structureItem = 1;
        const long moduleItem = 2;
        const long chargeItem = 3;
        const double lowSecurity = 0.4;
        var charge = StructureChargeCatalog.Require(catalog, type.Id);
        var module = StructureEquipmentCatalog.Require(catalog, moduleType);
        bool compatible = StructureAmmunitionRules.Compatible(module, charge);
        int capacity = compatible
            ? StructureAmmunitionRules.MaximumRounds(
                catalog.RequireItem(moduleType).Capacity ?? 0,
                PilotInventoryStore.Volume(catalog, type.Id)
            )
            : 0;
        checks.Add(
            new(ContentOperation.ChargeLoading, compatible, milestone, $"Structure magazine compatibility with module type {moduleType}.")
        );
        if (!compatible)
        {
            return false;
        }

        var hull = StructureCatalog.Require(catalog, Fortizar);
        var hullAttributes = catalog.FittingAttributes(hull.TypeId);
        var hullModifiers = StructureEquipmentCatalog.HullModifiers(catalog, hull.TypeId);
        StructureFittedEquipment[] equipment = [new(moduleItem, module.Fitting.FirstFlag, true, module)];
        StructureLoadedCharge[] loaded = [new(chargeItem, moduleItem, charge)];
        var definitions = StructureEquipmentCatalog.Definitions(catalog, hullAttributes, equipment, hullModifiers, loaded);
        var fit = StructureFittingRules.Calculate(
            structureItem,
            hullAttributes,
            equipment,
            hullModifiers,
            definitions,
            lowSecurity,
            loaded
        );
        StructureFittingRules.CheckOnlineSecurity(module, lowSecurity);
        StructureFittingRules.Check(hull, fit, equipment);
        var fittedModule = fit.Equipment[moduleItem];
        var fittedCharge = fit.Charges[moduleItem];
        _ = StructureAmmunitionRules.ReloadDeadline(fittedModule.GetValueOrDefault(DogmaAttributeId.ReloadTime), 0);

        bool operational =
            FittingCatalog.DefaultEffect(catalog, moduleType) == effect
            && (
                effect switch
                {
                    DogmaEffect.StructureEcm => StructureWeaponRules.MatchesElectronicWarfare(module.GroupId, effect)
                        && PlayerEwarRules.Define(moduleItem, moduleType, effect, fittedModule).Power.Jamming
                            != PlayerEwarRules.Define(moduleItem, moduleType, effect, module.Attributes).Power.Jamming,
                    DogmaEffect.StructureWarpDisruptor => module.GroupId == StructureWeaponRules.WarpDisruptorGroup
                        && TackleDefinitions.Define(moduleItem, moduleType, effect, fittedModule) is { MwdBlock: > 0 } tackle
                        && tackle.Range < module.Attributes.GetValueOrDefault(DogmaAttributeId.MaxRange),
                    DogmaEffect.StructurePointDefense => module.GroupId == StructureWeaponRules.PointDefenseGroup
                        && StructurePointDefense.Define(fittedModule, fittedCharge).Rounds <= capacity,
                    DogmaEffect.UseMissiles => StructureWeaponRules.MissileLauncher(module.GroupId)
                        && StandupLaunch(catalog, charge, fittedModule, fittedCharge, capacity),
                    _ => false,
                }
            );
        checks.Add(
            new(
                ContentOperation.Operation,
                operational,
                milestone,
                $"Loaded Fortizar fit validates {effect} with module type {moduleType}."
            )
        );
        return true;
    }

    private static bool StandupLaunch(
        CatalogDbContext catalog,
        StructureChargeProfile charge,
        IReadOnlyDictionary<DogmaAttributeId, double> module,
        IReadOnlyDictionary<DogmaAttributeId, double> fittedCharge,
        int capacity
    )
    {
        _ = StructureWeaponRules.ReadyAt(module.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime), 0);
        MissileFlightRules.Validate(MissileChargeCatalog.Drive(catalog, charge.TypeId, fittedCharge));
        if (!MissileDefinitions.IsFestivalCharge(charge.GroupId))
        {
            _ = MissileRules.Warhead(fittedCharge);
        }
        double blastRadius = fittedCharge.GetValueOrDefault(DogmaAttributeId.BombExplosionRange);
        double rounds = module.GetValueOrDefault(DogmaAttributeId.ChargeRate);
        return module.GetValueOrDefault(DogmaAttributeId.CapacitorNeed) == 0
            && rounds > 0
            && rounds <= capacity
            && rounds == Math.Truncate(rounds)
            && (charge.GroupId != (int)MissileChargeGroup.StructureGuidedBomb || double.IsFinite(blastRadius) && blastRadius > 0);
    }
}
