using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Thermal;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Weapons;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Thermal;

namespace Eden.World.Capsuleers;

internal sealed record CapsuleerChargeProfile(int Group, IReadOnlyDictionary<DogmaAttributeId, double> Attributes);

internal sealed record CapsuleerAmmunitionReload(long ReadyAt, long[] ModuleIds);

internal sealed partial class CapsuleerDefense
{
    private static readonly CatalogDefinition<OverloadProfile?> s_overloads = new("capsuleer-overload", OverloadCatalog.Definition);
    private static readonly CatalogDefinition<CapsuleerChargeProfile?> s_charges = new(
        "capsuleer-charge",
        (catalog, type) =>
        {
            if (catalog.FittingType(type) is not { CategoryId: (int)InventoryCategory.Charge } charge)
            {
                return null;
            }
            int group = charge.GroupId;
            return TurretChargeCatalog.Supported(catalog, type, group) ? new(group, catalog.FittingAttributes(type)) : null;
        }
    );

    private CapsuleerAmmunitionReload? ChooseAmmunition(
        DockedPilot pilot,
        CapsuleerDefenseEquipment module,
        CombatWeapon weapon,
        bool loaded,
        CapsuleerAttacker target,
        Eden.Gameplay.Flight.SpacePosition velocity,
        long now
    )
    {
        if (
            weapon.ChargeTypeId <= 0
            || weapon.Spool is not null
            || weapon.Vorton is not null
            || module.Effect is not (DogmaEffect.LaserFired or DogmaEffect.ProjectileFired)
            || database.Catalog.Definition(s_charges, weapon.ChargeTypeId) is not { } current
        )
        {
            return null;
        }
        List<PvpAmmunitionOption> choices = [];
        foreach (
            var stack in inventory
                .List(pilot.PilotId, pilot.ShipId)
                .Where(item => item.FlagId == (int)InventoryFlag.Cargo && item.CategoryId == (int)InventoryCategory.Charge)
        )
        {
            var charge = database.Catalog.Definition(s_charges, stack.TypeId);
            if (charge is null || !AmmunitionDefinitions.CompatibleTurretCharge(module.Attributes, charge.Group, charge.Attributes))
            {
                continue;
            }
            double Ratio(DogmaAttributeId attribute) =>
                charge.Attributes.GetValueOrDefault(attribute, 1) / Math.Max(.001, current.Attributes.GetValueOrDefault(attribute, 1));
            double scale = module.Attributes.GetValueOrDefault(DogmaAttributeId.DamageMultiplier);
            var attributes = charge.Attributes;
            var candidate = weapon with
            {
                ChargeTypeId = stack.TypeId,
                Damage = new DamageVector(
                    attributes.GetValueOrDefault(DogmaAttributeId.EmDamage),
                    attributes.GetValueOrDefault(DogmaAttributeId.ExplosiveDamage),
                    attributes.GetValueOrDefault(DogmaAttributeId.KineticDamage),
                    attributes.GetValueOrDefault(DogmaAttributeId.ThermalDamage)
                ).Scale(scale),
                Optimal = weapon.Optimal * Ratio(DogmaAttributeId.WeaponRangeMultiplier),
                Falloff = weapon.Falloff * Ratio(DogmaAttributeId.ChargeFalloffMultiplier),
                Tracking = weapon.Tracking * Ratio(DogmaAttributeId.ChargeTrackingMultiplier),
            };
            int rounds = Math.Max(1, (int)module.Attributes.GetValueOrDefault(DogmaAttributeId.ChargeRate));
            choices.Add(new(stack.Id, stack.TypeId, stack.Quantity / rounds, candidate));
        }
        double distance = Math.Max(0, pilot.Position!.DistanceTo(target.Position) - pilot.Flight.ShipRadius - target.Radius);
        double angular = CombatDamage.AngularVelocity(target.Position - pilot.Position!, target.Velocity - velocity);
        long selected = PvpResources.Ammunition(
            weapon,
            loaded,
            choices,
            distance,
            angular,
            target.Signature,
            module.Attributes.GetValueOrDefault(DogmaAttributeId.ReloadTime)
        );
        return selected == 0 ? null : ReloadAmmunition(pilot, module.Item.Id, [selected], now);
    }

    private CapsuleerAmmunitionReload? ChooseMissileAmmunition(
        DockedPilot pilot,
        CapsuleerDefenseEquipment module,
        CapsuleerAttacker target,
        long now
    )
    {
        long[] stacks = WorldActionScope.Inspect(database, world => SelectMissileStacks(world, pilot, module, target, now));
        return stacks.Length == 0 ? null : ReloadAmmunition(pilot, module.Item.Id, stacks, now);
    }

    private long[] SelectMissileStacks(
        WorldAction world,
        DockedPilot pilot,
        CapsuleerDefenseEquipment module,
        CapsuleerAttacker target,
        long now
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        long launcher = module.Item.Id;
        long[] bank = PilotWeaponBankStore.Members(world, pilot.ShipId, launcher);
        int rounds = (int)module.Attributes.GetValueOrDefault(DogmaAttributeId.ChargeRate);
        if (rounds <= 0 || bank.Any(id => world.Set<ModuleCooldown>().Find(id)?.ReadyAt > now))
        {
            return [];
        }
        var magazines = bank.Select(id => PilotAmmunitionStore.Contents(world, id)).ToArray();
        if (magazines.OfType<OwnedItem>().Any(item => !TargetedMissile(item.TypeId)))
        {
            return [];
        }
        int currentType = magazines[0]?.TypeId ?? 0;
        int loaded = magazines.Min(item => item is not null && item.TypeId == currentType ? item.Quantity / rounds : 0);
        var options = world
            .Filter<OwnedItem>(item => item.LocationId == pilot.ShipId)
            .Where(item => item.OwnerId == pilot.PilotId && item.FlagId == (int)InventoryFlag.Cargo && !item.Singleton && item.Quantity > 0)
            .AsEnumerable()
            .GroupBy(item => item.TypeId);
        var owner = world.Pilots.Find(pilot.PilotId)!;
        int volleySize = bank.Length * rounds;
        double capacity = catalog.RequireItem(module.Item.TypeId).Capacity ?? 0;
        int currentReserveVolleys = 0;
        List<PvpMissileAmmunition> choices = [];
        Dictionary<long, long[]> sources = [];
        foreach (var option in options)
        {
            if (
                catalog.FittingType(option.Key) is not { CategoryId: (int)InventoryCategory.Charge } type
                || !TargetedMissile(option.Key)
                || !MissileDefinitions.CompatibleCharge(module.Attributes, type.GroupId, catalog.FittingAttributes(option.Key))
            )
            {
                continue;
            }
            double volume = PilotInventoryStore.Volume(catalog, option.Key);
            if (volume <= 0)
            {
                continue;
            }
            int volleys = (int)
                Math.Min(
                    option.Sum(item => (long)item.Quantity) / volleySize,
                    Math.Floor(capacity / volume + InventoryDefinitions.ResourceTolerance) / rounds
                );
            if (volleys <= 0)
            {
                continue;
            }
            if (loaded > 0 && option.Key == currentType)
            {
                currentReserveVolleys = volleys;
                continue;
            }
            long[] ids = option.Select(item => item.Id).Order().ToArray();
            try
            {
                PilotSkillReader.CheckRequirements(world, catalog, pilot.PilotId, option.Key);
                var charge = new OwnedItem
                {
                    Id = ids[0],
                    OwnerId = pilot.PilotId,
                    TypeId = option.Key,
                    LocationId = launcher,
                    FlagId = (int)InventoryFlag.Cargo,
                    Quantity = rounds,
                };
                var fit = FittingCalculation.Read(world, catalog, owner, proposedCharge: charge);
                choices.Add(FromFit(charge, volleys, fit));
                sources.Add(charge.Id, ids);
            }
            catch (InvalidDataException)
            {
                // Untrained or invalid rounds stay in cargo and cannot mask another usable choice.
            }
        }
        if (choices.Count == 0)
        {
            return [];
        }
        PvpMissileAmmunition? current = null;
        if (loaded > 0)
        {
            var charge = magazines[Array.IndexOf(bank, launcher)]!;
            var snapshot = world.CachedFittingSnapshot(pilot.PilotId, pilot.ShipId, world.FitRevision(pilot.PilotId));
            current =
                snapshot?.Missiles is { } missiles
                && missiles.Charges.TryGetValue(charge.Id, out var attributes)
                && snapshot.Modules.TryGetValue(launcher, out var launcherAttributes)
                    ? Profile(
                        charge,
                        loaded,
                        attributes,
                        launcherAttributes.GetValueOrDefault(DogmaAttributeId.WeaponCycleTime),
                        missiles.DamageMultiplier
                    )
                    : FromFit(charge, loaded, FittingCalculation.Read(world, catalog, owner, retainSnapshot: false));
        }
        double distance = Math.Max(0, pilot.Position!.DistanceTo(target.Position) - pilot.Flight.ShipRadius - target.Radius);
        long selected = PvpResources.MissileAmmunition(
            current,
            currentReserveVolleys,
            choices,
            distance,
            target.Signature,
            target.Velocity.Length,
            module.Attributes.GetValueOrDefault(DogmaAttributeId.ReloadTime)
        );
        return sources.GetValueOrDefault(selected) ?? [];

        bool TargetedMissile(int typeId) =>
            catalog.FittingType(typeId) is { GroupId: int group }
            && FittingCatalog.DefaultEffect(catalog, typeId) == DogmaEffect.MissileLaunching
            && MissileChargeCatalog.Supported(catalog, typeId, group);

        PvpMissileAmmunition FromFit(OwnedItem charge, int volleys, FittingCalculation fit) =>
            Profile(
                charge,
                volleys,
                fit.Graph.Attributes(charge.Id),
                fit.Graph.Read(launcher, DogmaAttributeId.WeaponCycleTime),
                fit.Graph.Read(pilot.PilotId, DogmaAttributeId.MissileDamageMultiplier)
            );

        PvpMissileAmmunition Profile(
            OwnedItem charge,
            int volleys,
            IReadOnlyDictionary<DogmaAttributeId, double> attributes,
            double cycle,
            double multiplier
        ) =>
            new(
                charge.Id,
                charge.TypeId,
                volleys,
                cycle,
                MissileChargeCatalog.Drive(catalog, charge.TypeId, attributes).NominalRange,
                MissileRules.Warhead(attributes, multiplier)
            );
    }

    private CapsuleerAmmunitionReload? ReloadAmmunition(DockedPilot pilot, long module, long[] stacks, long now)
    {
        try
        {
            var transfer = ammunition.Load(pilot.PilotId, pilot.ShipId, [module], stacks, pilot.ShipId, now);
            long ready = checked(now + Math.Max(1, (long)Math.Ceiling(transfer.ReloadMilliseconds * TimeSpan.TicksPerMillisecond)));
            return new(ready, transfer.Magazines.Select(change => change.Current?.ModuleId).OfType<long>().Distinct().ToArray());
        }
        catch (InvalidDataException)
        {
            // Skills, bank membership and the current paid cycle remain the normal loader's authority.
            return null;
        }
    }

    private static double HeatedRange(CapsuleerDefenseEquipment module)
    {
        double range = module.Attributes.GetValueOrDefault(DogmaAttributeId.MaxRange);
        var bonus = module.Overload?.Bonuses.SingleOrDefault(bonus => bonus.Attribute == DogmaAttributeId.MaxRange);
        return bonus is null ? range : range * (1 + module.Attributes.GetValueOrDefault(bonus.SourceAttribute) / 100);
    }

    private bool Heat(
        DockedPilot pilot,
        CapsuleerDefenseEquipment module,
        CapsuleerModuleBudget budget,
        CapsuleerAttacker target,
        bool emergency,
        long now
    )
    {
        if (
            target.Npc
            || module.Overload is null
            || budget.HeatedCycles >= PvpResources.MaximumHeatedCycles
            || module.Effect
                is not (
                    DogmaEffect.LaserFired
                    or DogmaEffect.ProjectileFired
                    or DogmaEffect.UseMissiles
                    or DogmaEffect.WarpDisruptor
                    or DogmaEffect.WarpScrambler
                )
        )
        {
            return false;
        }
        double distance = Math.Max(0, pilot.Position!.DistanceTo(target.Position) - pilot.Flight.ShipRadius - target.Radius);
        return PvpResources.Heat(
            module.Effect,
            budget.HeatedCycles,
            shipHeat.Read(pilot.PilotId, pilot.ShipId, now),
            module.Item.Id,
            emergency,
            distance,
            module.Attributes.GetValueOrDefault(DogmaAttributeId.MaxRange),
            HeatedRange(module)
        );
    }

    private void SelectHeat(long pilot, long ship, long module, int type, bool selected, long now)
    {
        if (overloading.Requested(pilot, ship).Contains(module) == selected)
        {
            return;
        }
        if (database.Catalog.Definition(s_overloads, type) is { } profile)
        {
            overloading.Set(new(pilot, ship, module, profile.EffectId, OverloadScope.Module, selected, now));
        }
    }
}
