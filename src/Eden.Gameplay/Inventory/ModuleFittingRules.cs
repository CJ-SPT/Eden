using Eden.Gameplay.Combat;
using Eden.Gameplay.Defenses;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Inventory;

public enum ModuleRack
{
    Low,
    Medium,
    High,
    Rig,
}

public enum ModuleOnlineMode
{
    Docked,
    InSpaceWithCapacitorCost,
    InSpaceWithoutCapacitorCost,
}

public sealed class ModuleOnlineCapacitorException(int moduleTypeId, double currentPercent)
    : Exception("The ship does not have enough capacitor to bring this module online.")
{
    public int ModuleTypeId { get; } = moduleTypeId;
    public double CurrentPercent { get; } = currentPercent;
}

public sealed record ModuleFittingDefinition(ModuleRack Rack, bool Turret, bool Launcher, int MaximumGroup, int MaximumType)
{
    public int FirstFlag =>
        (int)(
            Rack switch
            {
                ModuleRack.Low => InventoryFlag.LowSlot0,
                ModuleRack.Medium => InventoryFlag.MediumSlot0,
                ModuleRack.Rig => InventoryFlag.RigSlot0,
                _ => InventoryFlag.HighSlot0,
            }
        );

    public DogmaAttributeId SlotAttribute =>
        Rack switch
        {
            ModuleRack.Low => DogmaAttributeId.LowSlots,
            ModuleRack.Medium => DogmaAttributeId.MediumSlots,
            ModuleRack.Rig => DogmaAttributeId.RigSlotsLeft,
            _ => DogmaAttributeId.HighSlots,
        };
}

public static class ModuleFittingRules
{
    // Build 3662168 appConst.onlineCapacitorChargeRatio and onlineCapacitorRemainderRatio.
    public const int OnlineCapacitorRequiredPercent = 95;
    public const int OnlineCapacitorRemainingPercent = 33;

    public static double CapacitorAfterOnlining(int moduleTypeId, double charge, double capacity)
    {
        if (capacity <= 0 || charge < capacity * (OnlineCapacitorRequiredPercent / 100.0))
        {
            throw new ModuleOnlineCapacitorException(moduleTypeId, capacity > 0 ? charge / capacity * 100 : 0);
        }
        return capacity * (OnlineCapacitorRemainingPercent / 100.0);
    }

    public static ModuleFittingDefinition? Define(
        int typeId,
        int groupId,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        IReadOnlySet<DogmaEffect> effects,
        bool passive = false
    )
    {
        bool supported =
            AreaWeaponRules.IsModule(groupId, typeId)
            || groupId == InterdictionRules.NullifierGroup && effects.Contains(DogmaEffect.InterdictionNullifier)
            || groupId == InterdictionRules.GeneratorGroup && effects.Contains(DogmaEffect.WarpDisruptSphere)
            || groupId == InterdictionRules.LauncherGroup && effects.Contains(DogmaEffect.UseMissiles)
            || groupId == CommandBurstRules.Group && effects.Any(CommandBurstRules.IsBurst)
            || groupId == CommandBurstRules.PhenomenaGroup
                && CommandBurstRules.IsPhenomena(typeId)
                && effects.Contains(DogmaEffect.TitanPhenomena)
            || groupId == SmartbombRules.Group && effects.Contains(DogmaEffect.Smartbomb)
            || groupId == SpatialModuleRules.CloakGroup && effects.Any(SpatialModuleRules.IsCloak)
            || SpatialModuleRules.IsDrive(groupId, typeId) && effects.Contains(SpatialModuleRules.JumpEffect(typeId))
            || groupId is InventoryDefinitions.GasScoopGroup or InventoryDefinitions.GasHarvesterGroup
                && effects.Contains(DogmaEffect.MiningClouds)
            || groupId == HackingRules.AnalyzerGroup && effects.Contains(DogmaEffect.Hacking)
            || groupId is ProbeScanRules.LauncherGroup or ProbeScanRules.SurveyLauncherGroup && effects.Contains(DogmaEffect.UseMissiles)
            || Enum.IsDefined((InformationGroup)groupId)
                && (InformationRules.Effect(groupId) is { } information ? effects.Contains(information) : true)
            || groupId == AssaultDamageControlRules.Group
                && (effects.Contains(DogmaEffect.AssaultDamageControl) || effects.Contains(DogmaEffect.EmergencyHullEnergizer))
            || typeId == BreacherRules.CounterType && effects.Contains(DogmaEffect.BreachControl)
            || groupId == SignatureSuppressionRules.Group && effects.Contains(DogmaEffect.SignatureSuppression)
            || AncillaryRepairRules.Kind(groupId) is { } ancillary
                && effects.Contains(AncillaryRepairRules.Effect(ancillary))
                && !InventoryDefinitions.RequiresSpecificShip(attributes)
            || RemoteAssistanceRules.Effect(groupId) is { } assistance
                && effects.Contains(assistance)
                && !InventoryDefinitions.RequiresSpecificShip(attributes)
            || CapacitorWarfareRules.Effect(groupId) is { } capacitor
                && effects.Contains(capacitor)
                && !InventoryDefinitions.RequiresSpecificShip(attributes)
            || RemoteRepairRules.Effect(groupId) is { } remote
                && effects.Contains(remote)
                && (groupId == RemoteRepairRules.MutadaptiveArmorGroup || !InventoryDefinitions.RequiresSpecificShip(attributes))
            || PlayerEwarRules.Groups.Contains(groupId)
                && !InventoryDefinitions.RequiresSpecificShip(attributes)
                && effects.Any(e => PlayerEwarRules.Matches(groupId, e))
            || groupId
                is TackleDefinitions.WebifierGroup
                    or TackleDefinitions.GrapplerGroup
                    or TackleDefinitions.WarpDisruptionGroup
                    or TackleDefinitions.WarpCoreStabilizerGroup
                && (groupId == TackleDefinitions.GrapplerGroup || !InventoryDefinitions.RequiresSpecificShip(attributes))
                && effects.Any(e => TackleDefinitions.Targeted(e) || e == DogmaEffect.WarpCoreStabilizer)
            || SupportModuleDefinitions.Effect(groupId, typeId) is { } support
                && effects.Contains(support)
                && (SupportModuleDefinitions.HighSlotGroup(groupId) || !InventoryDefinitions.RequiresSpecificShip(attributes))
            || MissileDefinitions.SupportedLauncher(groupId, attributes) && effects.Contains(DogmaEffect.UseMissiles)
            || groupId switch
            {
                InventoryDefinitions.MiningLaserGroup
                or InventoryDefinitions.StripMinerGroup
                or InventoryDefinitions.ModulatedMinerGroup
                or InventoryDefinitions.CitizenMiningLaserGroup => effects.Contains(DogmaEffect.MiningLaser)
                    && (
                        groupId == InventoryDefinitions.ModulatedMinerGroup
                        || MiningDefinitions.Family(groupId, attributes) == MiningFamily.Ice
                        || (
                            groupId == InventoryDefinitions.StripMinerGroup
                                ? MiningDefinitions.IsOreStripMiner(attributes)
                                : !InventoryDefinitions.RequiresSpecificShip(attributes)
                        )
                    )
                    && (
                        attributes.GetValueOrDefault(DogmaAttributeId.MiningDamageCloudChance) == 0
                        || MiningDefinitions.IsDeepCore(attributes)
                    ),
                ShieldBoostDefinitions.Group => effects.Contains(DogmaEffect.ShieldBoosting),
                Sovereignty.EntosisRules.ModuleGroup => effects.Contains(Sovereignty.EntosisRules.Effect),
                Flight.CapitalTravelRules.GeneratorGroup => Flight.CapitalTravelRules.ModuleField(typeId) is not null
                    && effects.Contains(DogmaEffect.CynosuralGeneration),
                Flight.IndustrialProtectionRules.Group => typeId == Flight.IndustrialProtectionRules.Module
                    && effects.Contains(DogmaEffect.IndustrialInvulnerability),
                Flight.ShipCompressionRules.Group => Flight.ShipCompressionRules.IsCompressor(typeId)
                    && effects.Contains(DogmaEffect.IndustrialItemCompression),
                Flight.CapitalModeRules.Group => Flight.CapitalModeRules.Effect(typeId) is { } mode && effects.Contains(mode),
                Flight.CapitalModeRules.CloneVatGroup => Flight.CapitalModeRules.Effect(typeId) is { } clone && effects.Contains(clone),
                Flight.CapitalTravelRules.EconomizerGroup => effects.Contains(DogmaEffect.JumpDriveEconomizer),
                Flight.CapitalTravelRules.TitanPortalGroup => typeId == Flight.CapitalTravelRules.TitanPortalGenerator
                    && effects.Contains(DogmaEffect.TitanJumpPortalGeneration),
                Flight.CapitalTravelRules.CovertPortalGroup => typeId == Flight.CapitalTravelRules.CovertPortalGenerator
                    && effects.Contains(DogmaEffect.CovertJumpPortalGeneration),
                CapitalTravelRules.IndustrialPortalGroup => typeId == CapitalTravelRules.IndustrialPortalGenerator
                    && effects.Contains(DogmaEffect.TitanJumpPortalGeneration),
                CapacitorBoosterDefinitions.Group => CapacitorBoosterDefinitions.IsSupported(groupId, attributes)
                    && effects.Contains(DogmaEffect.CapacitorBoosting),
                HullRepairDefinitions.Group => LocalRepairDefinitions.IsSupported(attributes)
                    && effects.Contains(DogmaEffect.StructureRepair),
                ArmorRepairDefinitions.Group => ArmorRepairDefinitions.IsSupported(attributes) && effects.Contains(DogmaEffect.ArmorRepair),
                HardenerDefinitions.ShieldGroup or HardenerDefinitions.CapitalShieldGroup => effects.Contains(
                    DogmaEffect.ActiveShieldResistance
                ),
                HardenerDefinitions.ArmorGroup or HardenerDefinitions.CapitalArmorGroup => effects.Contains(
                    DogmaEffect.ActiveArmorResistance
                ),
                HardenerDefinitions.ReactiveArmorGroup => effects.Contains(DogmaEffect.AdaptiveArmorHardener),
                PropulsionDefinitions.AfterburnerGroup => (
                    effects.Contains(DogmaEffect.Afterburner)
                    && !effects.Contains(DogmaEffect.Microwarpdrive)
                    && PropulsionDefinitions.HasSupportedHullRestrictions(attributes)
                )
                    || (
                        effects.Contains(DogmaEffect.Microwarpdrive)
                        && !effects.Contains(DogmaEffect.Afterburner)
                        && PropulsionDefinitions.IsSupportedMicrowarpdrive(attributes)
                    ),
                CombatDefinitions.EnergyWeaponGroup => (
                    typeId == (int)CombatWeaponType.CivilianGatlingRailgun || CombatDefinitions.IsSupportedAmmoTurret(groupId, attributes)
                ) && effects.Contains(DogmaEffect.LaserFired),
                CombatDefinitions.HybridWeaponGroup or CombatDefinitions.ProjectileWeaponGroup => CombatDefinitions.IsSupportedAmmoTurret(
                    groupId,
                    attributes
                ) && effects.Contains(DogmaEffect.ProjectileFired),
                CombatDefinitions.DisintegratorGroup => CombatDefinitions.IsSupportedAmmoTurret(groupId, attributes)
                    && effects.Contains(DogmaEffect.Disintegrator),
                CombatDefinitions.VortonGroup => CombatDefinitions.IsSupportedAmmoTurret(groupId, attributes)
                    && effects.Contains(DogmaEffect.Vorton),
                _ => typeId == (int)CombatWeaponType.CivilianGatlingRailgun && effects.Contains(DogmaEffect.LaserFired),
            };
        if ((!supported && !passive) || !effects.Contains(DogmaEffect.Online))
        {
            return null;
        }
        ModuleRack? rack =
            effects.Contains(DogmaEffect.LowPower) ? ModuleRack.Low
            : effects.Contains(DogmaEffect.MediumPower) ? ModuleRack.Medium
            : effects.Contains(DogmaEffect.HighPower) ? ModuleRack.High
            : null;
        return rack is null
            ? null
            : new(
                rack.Value,
                effects.Contains(DogmaEffect.TurretFitted),
                effects.Contains(DogmaEffect.LauncherFitted),
                checked((int)attributes.GetValueOrDefault(DogmaAttributeId.MaxGroupFitted)),
                checked((int)attributes.GetValueOrDefault(DogmaAttributeId.MaxTypeFitted))
            );
    }
}
