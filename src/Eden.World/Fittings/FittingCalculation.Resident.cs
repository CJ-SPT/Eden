using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Data;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Fittings;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Data.World.Skills;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Defenses;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Targeting;
using Eden.Gameplay.Thermal;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Combat.Weapons;
using Eden.World.Defenses;
using Eden.World.Fleets;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Mining;
using Eden.World.Propulsion;
using Eden.World.Repair;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Sovereignty;
using Eden.World.Storage;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Fittings;

internal sealed partial record FittingCalculation
{
    internal static FittingCalculation Read(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        Ship? ship = null,
        int? ownerTypeId = null,
        IReadOnlySet<long>? overloadedModules = null,
        OwnedItem[]? proposedModules = null,
        IReadOnlyDictionary<DogmaAttributeId, double>? ownerItemAttributes = null,
        bool retainSnapshot = true,
        OwnedItem? proposedCharge = null
    )
    {
        // A paid-cycle owner supplies its explicit overload selection. Neither
        // the module snapshot nor derived ship values may enter the normal cache.
        bool transient =
            !retainSnapshot
            || ownerTypeId is not null
            || overloadedModules is not null
            || proposedModules is not null
            || proposedCharge is not null;
        string? revision = transient ? null : world.FitRevision(pilot.Id);
        SessionPerformance.FittingCalculated();
        ship ??= pilot.ActiveShip;
        if (overloadedModules is not null && ship.OwnerId != pilot.Id)
        {
            throw new InvalidDataException("Overload selection requires an owned ship.");
        }
        var hull = catalog.FittingType(ship.TypeId)!;
        var hullAttributes = PilotFittingStore.ReadAttributes(catalog, ship.TypeId).ToDictionary();
        hullAttributes[DogmaAttributeId.Mass] = hull.Mass ?? 0;
        hullAttributes[DogmaAttributeId.CargoCapacity] = hull.Capacity ?? 0;
        if (hullAttributes.ContainsKey(DogmaAttributeId.PilotSecurityStatus))
        {
            hullAttributes[DogmaAttributeId.PilotSecurityStatus] = world.Set<SavedSecurityStatus>().Find(pilot.Id)?.Value ?? 0;
        }
        var items = proposedModules ?? world.FittedItems(pilot.Id, ship.Id);
        var moduleAttributes = items.ToDictionary(i => i.Id, i => MutaplasmidStore.Attributes(world, catalog, i.Id, i.TypeId));
        Dictionary<long, CatalogSubsystem>? subsystems = null;
        if (hull.GroupId == (int)HullClass.StrategicCruiser)
        {
            subsystems = [];
            HashSet<int> subsystemSlots = [];
            foreach (var item in items.Where(item => InventoryDefinitions.IsSubsystemSlot(item.FlagId)))
            {
                var part = SubsystemCatalog.Read(catalog, item.TypeId);
                if (part?.Fitting.HullTypeId != ship.TypeId || part.Fitting.Slot != item.FlagId || !subsystemSlots.Add(item.FlagId))
                {
                    throw new InvalidDataException("A fitted subsystem is incompatible with this strategic cruiser.");
                }
                subsystems.Add(item.Id, part);
                foreach (var (target, source) in StrategicCruiserRules.LayoutModifiers)
                {
                    hullAttributes[target] = hullAttributes.GetValueOrDefault(target) + moduleAttributes[item.Id].GetValueOrDefault(source);
                }
            }
        }
        var modules = items
            .Select(i => new FittingLocation(
                i,
                catalog.FittingType(i.TypeId)!.GroupId,
                InventoryDefinitions
                    .RequiredSkills.Select(p => moduleAttributes[i.Id].GetValueOrDefault(p.Skill))
                    .Where(v => v > 0)
                    .Select(v => checked((int)v))
                    .ToHashSet()
            ))
            .ToArray();
        var moduleIds = items.Select(i => i.Id).ToArray();
        var overloads = overloadedModules?.ToFrozenSet() ?? FrozenSet<long>.Empty;
        if (overloads.Except(moduleIds).Any())
        {
            throw new InvalidDataException("Overload selection must belong to this owned ship's fitted modules.");
        }
        var loaded = proposedModules is null ? world.LoadedFittingItems(pilot.Id, moduleIds) : [];
        if (proposedCharge is not null)
        {
            loaded = [.. loaded.Where(item => item.LocationId != proposedCharge.LocationId), proposedCharge];
        }
        var chargeAttributes = loaded
            .Select(i => i.TypeId)
            .Distinct()
            .ToDictionary(id => id, id => PilotFittingStore.ReadAttributes(catalog, id));
        var charges = loaded
            .Select(i => new FittingLocation(
                i,
                catalog.FittingType(i.TypeId)!.GroupId,
                InventoryDefinitions
                    .RequiredSkills.Select(p => chargeAttributes[i.TypeId].GetValueOrDefault(p.Skill))
                    .Where(v => v > 0)
                    .Select(v => checked((int)v))
                    .ToHashSet()
            ))
            .ToArray();
        var locations = modules.Concat(charges).ToArray();
        var implants = ImplantCatalog.ActiveSources(catalog, PilotImplantStore.ActiveImplants(world, pilot.Id));
        List<DogmaNode> nodes =
        [
            new(ship.Id, hullAttributes),
            new(
                pilot.Id,
                new Dictionary<DogmaAttributeId, double>
                {
                    [DogmaAttributeId.MissileDamageMultiplier] = 1,
                    [DogmaAttributeId.DroneControlDistance] = DroneRules.BaseControlRange,
                    [DogmaAttributeId.MiningDroneAmountPercent] = DroneRules.BaseMiningAmountPercent,
                    [DogmaAttributeId.MaxActiveDrones] = 0,
                }
            ),
        ];
        nodes.AddRange(loaded.Select(i => new DogmaNode(i.Id, chargeAttributes[i.TypeId])));
        nodes.AddRange(items.Select(i => new DogmaNode(i.Id, moduleAttributes[i.Id])));
        nodes.AddRange(implants.Select(i => i.Node));
        // Pinned IsOwnerModifiable excludes fitted modules. Pilot-owner modifiers
        // select loaded ammunition and explicit deployed-drone/fighter profiles.
        // Including modules lets mixed weapon/drone upgrades modify their own source bonuses.
        FittingLocation[] ownerTargets = charges;
        if (ownerTypeId is int ownerType)
        {
            var ownerAttributes = ownerItemAttributes ?? PilotFittingStore.ReadAttributes(catalog, ownerType);
            nodes.Add(new(OwnerTargetId, ownerAttributes));
            ownerTargets =
            [
                .. charges,
                new(
                    new OwnedItem { Id = OwnerTargetId, TypeId = ownerType },
                    catalog.FittingType(ownerType)!.GroupId,
                    InventoryDefinitions
                        .RequiredSkills.Select(p => checked((int)ownerAttributes.GetValueOrDefault(p.Skill)))
                        .Where(id => id > 0)
                        .ToHashSet()
                ),
            ];
        }
        List<DogmaModifier> modifiers = [];
        if (TacticalStanceRules.Supports(ship.TypeId))
        {
            var stance = PilotTacticalStanceStore.Current(ship, PilotTacticalStanceStore.HiddenModifier(world, ship));
            foreach (var (modifier, value) in TacticalStanceCatalog.Modifiers(catalog, ship.TypeId, stance))
            {
                Add(ship.Id, modifier, exempt: false, value: value);
            }
        }
        foreach (var charge in charges.Where(c => c.GroupId is MiningCrystalRules.Group or MiningCrystalRules.MercoxitGroup))
        {
            var parent = modules.Single(m => m.Item.Id == charge.Item.LocationId);
            if (
                !MiningLaserCatalog.Supported(catalog, parent.Item.TypeId, parent.GroupId)
                || !MiningCrystalCatalog.Supported(catalog, charge.Item.TypeId, charge.GroupId)
                || !MiningCrystalRules.Compatible(moduleAttributes[parent.Item.Id], charge.GroupId)
                || charge.Item.Quantity != 1
            )
            {
                throw new InvalidDataException("Invalid fitted mining crystal.");
            }
            foreach (var modifier in MiningCrystalRules.Modifiers)
            {
                // Older crystal definitions omit the duration program.
                if (!FittingCatalog.Effects(catalog, charge.Item.TypeId).Contains((DogmaEffect)modifier.EffectId))
                {
                    continue;
                }
                modifiers.Add(
                    new(
                        parent.Item.Id,
                        modifier.Attribute,
                        modifier.Operation,
                        new DogmaValue.Attribute(charge.Item.Id, modifier.Source),
                        true
                    )
                );
            }
        }
        foreach (var charge in charges.Where(c => SupportModuleDefinitions.IsScript(c.GroupId)))
        {
            var parent = modules.Single(m => m.Item.Id == charge.Item.LocationId);
            if (
                !(
                    InterdictionCatalog.Generator(catalog, parent.Item.TypeId)
                    || SupportModuleCatalog.Supported(catalog, parent.Item.TypeId, parent.GroupId)
                    || PlayerEwarCatalog.Supported(catalog, parent.Item.TypeId, parent.GroupId)
                    || RemoteAssistanceCatalog.Supported(catalog, parent.Item.TypeId, parent.GroupId)
                    || HardenerDefinitions.IsFlex(parent.GroupId) && HardenerCatalog.Supported(catalog, parent.Item.TypeId, parent.GroupId)
                )
                || !ScriptCatalog.Supported(catalog, charge.Item.TypeId, charge.GroupId)
                || !SupportModuleDefinitions.CompatibleScript(
                    parent.GroupId,
                    charge.GroupId,
                    moduleAttributes[parent.Item.Id],
                    chargeAttributes[charge.Item.TypeId]
                )
                || charge.Item.Quantity != 1
            )
            {
                throw new InvalidDataException("Invalid fitted support module script.");
            }
            foreach (var modifier in ScriptCatalog.Modifiers(catalog, charge.Item.TypeId))
            {
                // Scripts modify their containing module, independently of the
                // stacking sequence applied by that module to equipment/ship.
                modifiers.Add(
                    new(
                        parent.Item.Id,
                        modifier.Attribute,
                        modifier.Operation,
                        new DogmaValue.Attribute(charge.Item.Id, modifier.SourceAttribute),
                        true
                    )
                );
            }
        }
        foreach (var charge in charges.Where(c => CommandBurstRules.IsCharge(c.GroupId)))
        {
            var parent = modules.Single(m => m.Item.Id == charge.Item.LocationId);
            if (!CommandBurstRules.Compatible(parent.GroupId, charge.GroupId, moduleAttributes[parent.Item.Id]))
            {
                throw new InvalidDataException("Invalid loaded command burst charge.");
            }
            modifiers.AddRange(CommandBurstCatalog.ChargeModifiers(parent.Item.Id, charge.Item.Id));
        }
        modifiers.AddRange(CommandBurstStore.Modifiers(world, catalog, ship.Id, pilot.Id, modules));
        bool catalogHull = HullCatalog.UsesCatalogBonuses(catalog, ship.TypeId);
        foreach (var role in catalogHull ? [] : FittingRules.RookieResistanceModifiers)
        {
            hullAttributes.TryAdd(role.Resonance, 1);
            modifiers.Add(new(ship.Id, role.Resonance, DogmaOperation.PostPercent, new DogmaValue.Attribute(ship.Id, role.Bonus), true));
        }
        // Build 3662168 effect 5000 applies the Ibis role to pilot-owned
        // missile ammunition, independently of launcher damage upgrades.
        foreach (
            var charge in charges.Where(c =>
                !catalogHull
                && MissileDefinitions.ChargeGroups.Contains(c.GroupId)
                && c.RequiredSkills.Contains((int)MissileSkill.MissileLauncherOperation)
            )
        )
        {
            modifiers.Add(
                new(
                    charge.Item.Id,
                    DogmaAttributeId.KineticDamage,
                    DogmaOperation.PostPercent,
                    new DogmaValue.Attribute(ship.Id, DogmaAttributeId.RookieMissileKineticBonus),
                    true
                )
            );
        }
        var activeRows = world
            .Filter<ActiveFittedModule>(a => a.ShipId == ship.Id)
            .AsEnumerable()
            .Where(a => a.Reactive is null || a.ExpiresAt > 0)
            .ToArray();
        var activeModules = activeRows.ToDictionary(a => a.ModuleId, a => a.Reactive is { Overloaded: false } ? 0 : a.ExpiresAt);
        var reactiveArmor = activeRows.Where(a => a.Reactive is not null).ToDictionary(a => a.ModuleId, a => a.Reactive!.Resonance);
        var incoming = world
            .Set<WorldTackle>()
            .Where(t => t.TargetId == ship.Id && t.TargetKind == TackleTargetKind.Ship)
            .AsEnumerable()
            .Select(t => t.Module())
            .ToArray();
        modifiers.AddRange(TackleDefinitions.Modifiers(ship.Id, incoming));
        var gunneryModules = modules.Where(m => m.RequiredSkills.Contains((int)CombatSkill.Gunnery)).Select(m => m.Item.Id).ToArray();
        foreach (var assistance in PilotRemoteAssistanceStore.Active(world, ship.Id))
        {
            modifiers.AddRange(RemoteAssistanceRules.Modifiers(ship.Id, gunneryModules, assistance.Module, assistance.EdgeDistance));
        }
        var npcEwar = NpcEwarStore.Active(world, ship.Id);
        var turrets = modules
            .Where(m =>
                m.GroupId
                    is CombatDefinitions.EnergyWeaponGroup
                        or CombatDefinitions.HybridWeaponGroup
                        or CombatDefinitions.ProjectileWeaponGroup
                || m.Item.TypeId == (int)CombatWeaponType.CivilianGatlingRailgun
            )
            .Select(m => m.Item.Id)
            .ToArray();
        modifiers.AddRange(
            PlayerEwarRules.Modifiers(
                ship.Id,
                turrets,
                charges
                    .Where(c => chargeAttributes[c.Item.TypeId].ContainsKey(DogmaAttributeId.ExplosionRadius))
                    .Select(c => c.Item.Id)
                    .ToArray(),
                PlayerEwarStore.Active(world, ship.Id)
            )
        );
        modifiers.AddRange(
            NpcEwarRules.Modifiers(
                ship.Id,
                turrets,
                npcEwar,
                charges
                    .Where(c => chargeAttributes[c.Item.TypeId].ContainsKey(DogmaAttributeId.ExplosionRadius))
                    .Select(c => c.Item.Id)
                    .ToArray()
            )
        );
        foreach (var module in modules.Where(m => m.Item.Online && incoming.Any(t => t.MwdBlock > 0)))
        {
            if (FittingCatalog.Effects(catalog, module.Item.TypeId).Contains(DogmaEffect.Microwarpdrive))
            {
                modifiers.Add(
                    new(
                        module.Item.Id,
                        DogmaAttributeId.ActivationBlocked,
                        DogmaOperation.Add,
                        new DogmaValue.Constant(incoming.Sum(t => t.MwdBlock)),
                        true
                    )
                );
            }
        }
        foreach (var module in modules)
        {
            if (module.GroupId == EntosisRules.ModuleGroup && EntosisCatalog.CpuModifier(catalog, module.Item.TypeId) is { } cpuModifier)
            {
                Add(module.Item.Id, cpuModifier, true);
            }
            if (subsystems?.GetValueOrDefault(module.Item.Id) is { } subsystem)
            {
                foreach (var modifier in subsystem.Modifiers)
                {
                    Add(module.Item.Id, modifier, true);
                }
                continue;
            }
            if (
                module.Item.Online
                && module.GroupId is CapitalModeRules.Group or CapitalModeRules.CloneVatGroup
                && activeModules.ContainsKey(module.Item.Id)
            )
            {
                int type = module.Item.TypeId;
                bool bastion = CapitalModeRules.Effect(type) == DogmaEffect.Bastion;
                foreach (var modifier in CapitalModeCatalog.Modifiers(catalog, type))
                {
                    Add(
                        module.Item.Id,
                        modifier,
                        !CapitalModeCatalog.SharesStackingPenalty(type, modifier),
                        bastion && CapitalModeCatalog.ModifiesMissileVelocity(modifier) ? IsNotRapidHeavyCharge : null
                    );
                }
            }
            if (
                subsystems is not null
                && module.Item.TypeId == CapitalTravelRules.CovertGenerator
                && FittingCatalog.Effects(catalog, module.Item.TypeId).Contains(DogmaEffect.CovertCloakCpu)
            )
            {
                foreach (
                    var modifier in PassiveCatalog.Modifiers(catalog, module.Item.TypeId).Where(m => m.Phase == PassiveEffectPhase.Fitted)
                )
                {
                    Add(module.Item.Id, modifier, true);
                }
            }
            if (SpatialModuleCatalog.Supported(catalog, module.Item.TypeId, module.GroupId))
            {
                foreach (var modifier in SpatialModuleCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    if (
                        modifier.Phase == PassiveEffectPhase.Fitted
                        || module.Item.Online && (modifier.Phase == PassiveEffectPhase.Online || activeModules.ContainsKey(module.Item.Id))
                    )
                    {
                        Add(module.Item.Id, modifier, false);
                    }
                }
                if (module.Item.Online && SpatialModuleRules.IsDriveGroup(module.GroupId) && activeModules.ContainsKey(module.Item.Id))
                {
                    modifiers.Add(
                        new(
                            ship.Id,
                            DogmaAttributeId.SignatureRadius,
                            DogmaOperation.PostPercent,
                            new DogmaValue.Attribute(module.Item.Id, DogmaAttributeId.SignatureRadiusBonusPercent)
                        )
                    );
                }
            }
            if (
                module.Item.Online
                && module.GroupId == AssaultDamageControlRules.Group
                && AssaultDamageControlCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
                && module.Item.TypeId != BreacherRules.CounterType
            )
            {
                bool active = activeModules.ContainsKey(module.Item.Id);
                if (FittingCatalog.DefaultEffect(catalog, module.Item.TypeId) == DogmaEffect.EmergencyHullEnergizer)
                {
                    if (active)
                    {
                        modifiers.AddRange(AssaultDamageControlRules.EnergizerModifiers(module.Item.Id, ship.Id));
                    }
                }
                else
                {
                    var control = AssaultDamageControlRules.Define(module.Item.Id, module.Item.TypeId, moduleAttributes[module.Item.Id]);
                    modifiers.AddRange(AssaultDamageControlRules.Modifiers(control, ship.Id, true, active));
                }
            }
            if (
                module.Item.Online
                && module.GroupId == SignatureSuppressionRules.Group
                && SignatureSuppressionCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
            )
            {
                foreach (var modifier in SignatureSuppressionCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    if (modifier.Phase == PassiveEffectPhase.Online || activeModules.ContainsKey(module.Item.Id))
                    {
                        Add(module.Item.Id, modifier, false);
                    }
                }
            }
            if (
                module.Item.Online
                && activeModules.ContainsKey(module.Item.Id)
                && InterdictionCatalog.Generator(catalog, module.Item.TypeId)
            )
            {
                modifiers.Add(
                    new(
                        ship.Id,
                        DogmaAttributeId.DisallowAssistance,
                        DogmaOperation.Add,
                        new DogmaValue.Attribute(module.Item.Id, DogmaAttributeId.DisallowAssistance),
                        true
                    )
                );
                modifiers.Add(
                    new(
                        ship.Id,
                        DogmaAttributeId.SignatureRadius,
                        DogmaOperation.PostPercent,
                        new DogmaValue.Attribute(module.Item.Id, DogmaAttributeId.FieldSignatureRadiusBonus),
                        true
                    )
                );
            }
            if (module.GroupId == (int)HullBonusEquipmentGroup.BurstJammer)
            {
                // Pinned fitted effect 6660 suppresses bubble immunity even while the jammer is offline.
                modifiers.Add(
                    new(
                        ship.Id,
                        DogmaAttributeId.WarpBubbleImmune,
                        DogmaOperation.PostAssignment,
                        new DogmaValue.Attribute(module.Item.Id, DogmaAttributeId.WarpBubbleImmuneModifier),
                        true
                    )
                );
            }
            if (module.Item.Online && InterdictionCatalog.Nullifier(catalog, module.Item.TypeId))
            {
                foreach (var modifier in InterdictionCatalog.NullifierOnlineModifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, false);
                }
                if (activeModules.ContainsKey(module.Item.Id))
                {
                    modifiers.Add(
                        new(
                            ship.Id,
                            DogmaAttributeId.WarpBubbleImmune,
                            DogmaOperation.PreAssignment,
                            new DogmaValue.Attribute(module.Item.Id, DogmaAttributeId.WarpBubbleImmuneBonus),
                            true
                        )
                    );
                }
            }
            if (module.Item.Online && AreaWeaponRules.IsModule(module.GroupId, module.Item.TypeId))
            {
                foreach (var modifier in AreaWeaponCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, false);
                }
            }
            if (InventoryDefinitions.IsRigSlot(module.Item.FlagId))
            {
                if (!RigCatalog.Supported(catalog, module.Item.TypeId, module.GroupId))
                {
                    throw new InvalidDataException("Unsupported fitted ship rig.");
                }
                foreach (var modifier in RigCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, false);
                }
                continue;
            }
            if (
                module.Item.Online
                && module.GroupId == TackleDefinitions.WarpCoreStabilizerGroup
                && TackleCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
            )
            {
                foreach (var modifier in TackleCatalog.CoreModifiers(catalog, module.Item.TypeId))
                {
                    if (modifier.Phase == PassiveEffectPhase.Online || activeModules.ContainsKey(module.Item.Id))
                    {
                        Add(module.Item.Id, modifier, false);
                    }
                }
            }
            if (
                module.Item.Online
                && activeModules.ContainsKey(module.Item.Id)
                && SupportModuleCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
            )
            {
                foreach (var modifier in SupportModuleCatalog.Modifiers(catalog, module.Item.TypeId, module.GroupId))
                {
                    Add(module.Item.Id, modifier, false);
                }
            }
            if (RemoteRepairCatalog.Supported(catalog, module.Item.TypeId, module.GroupId))
            {
                foreach (var modifier in RemoteRepairCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, true);
                }
            }
            if (WeaponCatalog.Supported(catalog, module.Item.TypeId, module.GroupId))
            {
                foreach (var modifier in WeaponCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, true);
                }
            }
            if (
                module.Item.Online
                && activeModules.ContainsKey(module.Item.Id)
                && HardenerCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
            )
            {
                foreach (var modifier in HardenerCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, false);
                }
                if (reactiveArmor.TryGetValue(module.Item.Id, out var armor))
                {
                    modifiers.AddRange(HardenerCatalog.ReactiveModifiers(ship.Id, module.Item.Id, armor));
                }
            }
            if (module.Item.Online && MicrowarpdriveCatalog.Supported(catalog, module.Item.TypeId, module.GroupId))
            {
                foreach (var modifier in PassiveCatalog.Modifiers(catalog, module.Item.TypeId))
                {
                    Add(module.Item.Id, modifier, false);
                }
                if (activeModules.ContainsKey(module.Item.Id))
                {
                    Add(module.Item.Id, MicrowarpdriveCatalog.SignatureModifier, false);
                }
            }
            if (
                !PassiveCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
                && !Eden.World.Information.InformationCatalog.Supported(catalog, module.Item.TypeId, module.GroupId)
                && !Eden.World.Exploration.ProbeCatalog.Launcher(catalog, module.Item.TypeId, module.GroupId)
                && !CommandBurstCatalog.Module(catalog, module.Item.TypeId, module.GroupId)
                && module.GroupId != Eden.Gameplay.Flight.CapitalTravelRules.EconomizerGroup
            )
            {
                continue;
            }
            foreach (var modifier in PassiveCatalog.Modifiers(catalog, module.Item.TypeId))
            {
                if (modifier.Phase == PassiveEffectPhase.Fitted || module.Item.Online)
                {
                    Add(module.Item.Id, modifier, false);
                }
            }
        }
        foreach (var modifier in HullCatalog.Modifiers(catalog, ship.TypeId))
        {
            Add(ship.Id, modifier, true);
        }
        modifiers.AddRange(ImplantCatalog.SetModifiers(implants));
        foreach (var implant in implants)
        {
            foreach (var modifier in implant.Modifiers.Where(m => !ImplantCatalog.TargetsCharacterLocation(m)))
            {
                Add(implant.Node.Id, modifier, true);
            }
        }
        var boosterPenaltyMultipliers = CombatBoosterCatalog.HullPenaltyMultipliers(catalog, ship.TypeId);
        foreach (var booster in PilotBoosterStore.ActiveDogma(world, pilot.Id, world.FittingTime))
        {
            foreach (var modifier in booster.Effects.Modifiers)
            {
                Add(
                    booster.ItemId,
                    modifier.Target,
                    true,
                    value: modifier.Value * boosterPenaltyMultipliers.GetValueOrDefault(modifier.Target.SourceAttribute, 1)
                );
            }
        }
        List<(int Skill, PassiveModifier Modifier)> skillModifiers = [];
        // MiningRules owns work-skill yield. Astrogeology is also a direct barge
        // prerequisite and must not enter the hull graph as a second multiplier.
        var hullSkills = HullCatalog.Skills(catalog, ship.TypeId).Where(skill => !MiningDefinitions.OwnsYieldSkill(skill)).ToHashSet();
        var relevantSkills = PassiveModules
            .Skills.Concat(MissileDefinitions.Skills)
            .Concat([Eden.Gameplay.Flight.WarpCapacitorRules.WarpDriveOperationSkill])
            .Concat(AdvancedWeaponRules.Skills)
            .Concat([AreaWeaponRules.BombDeploymentSkill, AreaWeaponRules.DefenderSkill, AreaWeaponRules.ProjectorSkill])
            .Concat(
                modules.Any(module => DoomsdayRules.EffectForType(module.Item.TypeId) is not null)
                    ? [DoomsdayRules.OperationSkill, DoomsdayRules.RapidFiringSkill, DoomsdayFieldRules.DisruptiveLanceOperation]
                    : Array.Empty<int>()
            )
            .Concat(modules.Any(m => m.GroupId == CommandBurstRules.Group) ? CommandBurstCatalog.Skills : [])
            .Concat(modules.Any(m => m.GroupId == CommandBurstRules.PhenomenaGroup) ? [CommandBurstRules.SpatialPhenomenaGeneration] : [])
            .Concat(Eden.Gameplay.Exploration.ProbeScanRules.Skills)
            .Concat([(int)MiningSkill.GasHarvesting, (int)MiningSkill.IceHarvesting])
            .Concat([Eden.Gameplay.Exploration.HackingRules.HackingSkill, Eden.Gameplay.Exploration.HackingRules.ArchaeologySkill])
            .Concat(Enum.GetValues<ElectronicWarfareSkill>().Select(s => (int)s))
            .Concat(
                modules.Any(m => HardenerDefinitions.BenefitsFromResistancePhasing(m.GroupId))
                    ? [HardenerDefinitions.ResistancePhasingSkill]
                    : []
            )
            .Concat(hullSkills)
            .Concat(
                hull.GroupId is (int)HullClass.Titan or (int)HullClass.CapitalIndustrial
                    ? [Eden.Gameplay.Flight.CapitalModeRules.CloningFacilityOperation]
                    : []
            )
            .Concat(
                Eden.Gameplay.Flight.CapitalTravelRules.JumpDrive(hull.GroupId)
                    ?
                    [
                        Eden.Gameplay.Flight.CapitalTravelRules.JumpDriveOperation,
                        Eden.Gameplay.Flight.CapitalTravelRules.JumpDriveCalibration,
                        Eden.Gameplay.Flight.CapitalTravelRules.JumpFuelConservation,
                    ]
                    : Array.Empty<int>()
            )
            .Concat(
                modules.Any(module => Eden.Gameplay.Flight.CapitalTravelRules.ModuleField(module.Item.TypeId) is not null)
                    ? [Eden.Gameplay.Flight.CapitalTravelRules.CynosuralFieldTheory]
                    : Array.Empty<int>()
            )
            .Concat(Enum.GetValues<RemoteRepairSkill>().Select(s => (int)s))
            .Concat(Enum.GetValues<Eden.Gameplay.Information.InformationSkill>().Select(s => (int)s))
            .Concat(Enum.GetValues<CapacitorEmissionSkill>().Select(s => (int)s))
            .Concat(Enum.GetValues<RiggingSkill>().Select(s => (int)s))
            .Concat([OverloadRules.ThermodynamicsSkill, SpatialModuleRules.MicroJumpSkill, SmartbombRules.EnergyPulseWeaponsSkill])
            .Concat(
                modules.Any(m => m.GroupId == SpatialModuleRules.CapitalMicroJumpGroup) ? [SpatialModuleRules.CapitalMicroJumpSkill] : []
            )
            .Concat(Enum.GetValues<NaniteRepairSkill>().Select(s => (int)s))
            // Drone work/damage skills remain owned by DroneRules.ApplySkills.
            .Concat([(int)DroneSkill.Drones, (int)DroneSkill.DroneAvionics, (int)DroneSkill.AdvancedDroneAvionics])
            .Concat(
                catalog
                    .Definitions.PublishedSkills.Values.Where(skill => skill.UserCreated && !skill.Deleted)
                    .Select(skill => skill.Definition.TypeId)
            )
            .Distinct()
            .ToArray();
        var trained =
            world is EconomyTransaction
                ? null
                : world
                    .Set<PilotSkill>()
                    .Where(s => s.PilotId == pilot.Id && Enumerable.Contains(relevantSkills, s.TypeId))
                    .Select(s => s.TypeId)
                    .ToHashSet();
        var grants = PilotSkillReader.VirtualSkills(world, catalog, pilot.Id);
        var activeSkills = relevantSkills
            .Where(skill =>
                hullSkills.Contains(skill)
                || grants.ContainsKey(skill)
                || (trained?.Contains(skill) ?? world.SkillPoints(pilot.Id, skill).HasValue)
            )
            .ToArray();
        var skillIds = activeSkills
            .Concat(Enum.GetValues<FittingSkill>().Select(s => (int)s))
            .Concat(Enum.GetValues<DefenseSkill>().Select(s => (int)s))
            .Concat(Enum.GetValues<TargetingSkill>().Select(s => (int)s))
            .Distinct()
            .ToArray();
        var levels = PilotSkillReader.OperationalLevels(world, catalog, pilot.Id, skillIds, grants);
        foreach (int skill in activeSkills)
        {
            int level = levels.GetValueOrDefault(skill);
            if (level == 0 && !Enumerable.Contains(hullSkills, skill))
            {
                continue;
            }
            var attributes = PilotFittingStore
                .ReadAttributes(catalog, skill)
                .ToImmutableDictionary()
                .SetItem(DogmaAttributeId.SkillLevel, level);
            nodes.Add(new(skill, attributes));
            var modifiersForSkill = skill switch
            {
                OverloadRules.ThermodynamicsSkill => OverloadCatalog.ThermodynamicsModifiers(catalog),
                (int)NaniteRepairSkill.Operation or (int)NaniteRepairSkill.Interfacing => NaniteRepairCatalog.SkillModifiers(
                    catalog,
                    skill
                ),
                _ => PassiveCatalog.Modifiers(catalog, skill),
            };
            foreach (var modifier in modifiersForSkill)
            {
                Add(skill, modifier, true);
                if (modifier.Domain != ModifierDomain.Item)
                {
                    skillModifiers.Add((skill, modifier));
                }
            }
        }
        // Local hardener and support markers carry the funded overload interval.
        // Their modifier sources must also reach ship, weapon and drone consumers.
        foreach (
            var module in modules.Where(m => activeModules.GetValueOrDefault(m.Item.Id) > 0 && !Enumerable.Contains(overloads, m.Item.Id))
        )
        {
            if (HardenerDefinitions.Effect(module.GroupId) is null && SupportModuleDefinitions.Effect(module.GroupId) is null)
            {
                continue;
            }
            if (OverloadCatalog.Definition(catalog, module.Item.TypeId) is { } profile)
            {
                modifiers.AddRange(OverloadRules.Modifiers(profile, module.Item.Id, true));
            }
        }
        foreach (var module in modules.Where(m => Enumerable.Contains(overloads, m.Item.Id)))
        {
            var profile = OverloadCatalog.Definition(catalog, module.Item.TypeId);
            if (
                profile is null
                || !module.Item.Online
                || levels.GetValueOrDefault(OverloadRules.ThermodynamicsSkill) < profile.RequiredThermodynamics
                || ModuleConditionPersistence.Read(world, catalog, module.Item).BurnedOut
            )
            {
                throw new InvalidDataException("Overload requires a working online supported module and the earned Thermodynamics level.");
            }
            modifiers.AddRange(OverloadRules.Modifiers(profile, module.Item.Id, true));
        }
        if (Eden.World.Exploration.AbyssalEnvironmentStore.ForShip(world, ship) is { } environment)
        {
            modifiers.AddRange(Eden.Gameplay.Exploration.AbyssalEnvironmentRules.Modifiers(ship.Id, hullAttributes, environment));
            foreach (var module in modules)
            {
                var values = moduleAttributes[module.Item.Id];
                bool turret =
                    CombatDefinitions.IsSupportedAmmoTurret(module.GroupId, values) || CombatDefinitions.IsAdvancedTurret(module.GroupId);
                modifiers.AddRange(
                    Eden.Gameplay.Exploration.AbyssalEnvironmentRules.Modifiers(
                        module.Item.Id,
                        values,
                        environment,
                        turret,
                        module.GroupId == 40
                    )
                );
            }
        }
        if (Eden.World.Exploration.WormholeEnvironmentStore.At(catalog, ship.Position) is { } wormhole)
        {
            static Eden.Gameplay.Exploration.WormholeEffectTarget Target(FittingLocation item) =>
                new(item.Item.Id, item.GroupId, item.RequiredSkills);
            modifiers.AddRange(
                Eden.Gameplay.Exploration.WormholeEnvironmentRules.Modifiers(
                    wormhole,
                    ship.Id,
                    modules.Select(Target).ToArray(),
                    locations.Select(Target).ToArray(),
                    ownerTargets.Select(Target).ToArray()
                )
            );
        }
        SovereigntyStabilityStore.AddModifiers(world, catalog, ship, modules, module => moduleAttributes[module.Item.Id], modifiers);
        var requested = modifiers
            .Select(m => m.Attribute)
            .Concat([DogmaAttributeId.ModuleRepairRate, DogmaAttributeId.ModuleRepairCostMultiplier])
            .Concat(modifiers.SelectMany(m => DogmaValue.References(m.Source)).Select(v => v.AttributeId))
            .ToHashSet();
        Dictionary<DogmaAttributeId, DogmaAttributeDefinition> definitions = [];
        while (requested.Count > 0)
        {
            var rows = requested
                .Select(id => new FittingAttributeCatalogEntry(id, catalog.Read(CatalogData.Client.Dogmaattributes, (long)id)))
                .Where(entry => entry.Definition is not null)
                .ToArray();
            foreach (var id in requested)
            {
                definitions[id] = new(id, 0);
            }
            requested.Clear();
            foreach (var row in rows)
            {
                var a = row.Definition!;
                var id = row.Id;
                var definition = new DogmaAttributeDefinition(
                    id,
                    a.DefaultValue ?? 0,
                    a.Stackable != 0,
                    a.MaxAttributeID is long max ? (DogmaAttributeId)checked((int)max) : null,
                    a.MinAttributeID is long min ? (DogmaAttributeId)checked((int)min) : null,
                    a.DataType is 10 or 11 or 12
                );
                definitions[id] = definition;
                foreach (var bound in new[] { definition.Maximum, definition.Minimum })
                {
                    if (bound is { } limit && !definitions.ContainsKey(limit))
                    {
                        requested.Add(limit);
                    }
                }
            }
        }
        var graph = new DogmaGraph(nodes, modifiers, definitions);
        var bonuses = skillModifiers
            .Select(s => new FittingSkillBonus(s.Skill, s.Modifier, graph.Read(s.Skill, s.Modifier.SourceAttribute)))
            .ToArray();
        if (revision is not null)
        {
            // Share evaluated values, never the mutable graph or tracked entities.
            // Transaction completion publishes the snapshot; rollback discards it.
            world.StageFittingSnapshot(
                pilot.Id,
                ship.Id,
                revision,
                FittingSnapshot.Capture(graph, pilot.Id, ship.Id, modules, charges, bonuses)
            );
        }
        return new(graph, ship.Id, pilot.Id, modules, bonuses, charges, levels) { Transient = transient, OverloadedModules = overloads };

        // Build 3662168's Bastion description excludes rapid heavy launchers. The loaded charge also misses the range bonus.
        bool IsNotRapidHeavyCharge(FittingLocation target) =>
            !modules.Any(module => module.GroupId == (int)MissileLauncherGroup.RapidHeavy && module.Item.Id == target.Item.LocationId);

        void Add(long source, PassiveModifier modifier, bool exempt, Predicate<FittingLocation>? applies = null, double? value = null)
        {
            IEnumerable<long> targets = modifier.Selector switch
            {
                ModifierSelector.Group when modifier.Domain == ModifierDomain.Character => implants
                    .Where(i => i.GroupId == modifier.SelectionId && i.Node.Attributes.ContainsKey(modifier.Attribute))
                    .Select(i => i.Node.Id),
                ModifierSelector.Group => locations.Where(m => m.GroupId == modifier.SelectionId).Select(m => m.Item.Id),
                ModifierSelector.RequiredSkill => locations
                    .Where(m => modifier.SelectionId is int skill && m.RequiredSkills.Contains(skill) && (applies is null || applies(m)))
                    .Select(m => m.Item.Id),
                ModifierSelector.OwnerRequiredSkill => ownerTargets
                    .Where(m => m.RequiredSkills.Contains(modifier.SelectionId!.Value))
                    .Select(m => m.Item.Id),
                ModifierSelector.Location => modules.Select(m => m.Item.Id),
                _ =>
                [
                    modifier.Domain switch
                    {
                        ModifierDomain.Ship => ship.Id,
                        ModifierDomain.Character => pilot.Id,
                        _ => source,
                    },
                ],
            };
            foreach (long target in targets)
            {
                DogmaValue amount = value is double raw
                    ? new DogmaValue.Constant(raw)
                    : new DogmaValue.Attribute(source, modifier.SourceAttribute);
                modifiers.Add(new(target, modifier.Attribute, modifier.Operation, amount, exempt));
            }
        }
    }
}
