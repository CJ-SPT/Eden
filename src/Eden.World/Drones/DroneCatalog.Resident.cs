using Eden.Data.Catalog;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Drones;

internal static partial class DroneCatalog
{
    internal static DroneProfile Profile(WorldAction world, CatalogDbContext catalog, OwnedItem item) =>
        MutationCatalog.IsResult(catalog, item.TypeId)
            ? Profile(catalog, item.TypeId, MutaplasmidStore.Attributes(world, catalog, item.Id, item.TypeId))
            : Profile(catalog, item.TypeId);

    internal static DroneProfile Skilled(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        OwnedItem item,
        long? controller = null
    ) => Skilled(world, catalog, pilotId, item.TypeId, controller, item.Id);

    internal static DroneProfile Skilled(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        int typeId,
        long? controllerShipId = null,
        long? itemId = null
    )
    {
        bool dynamic = itemId is not null && MutationCatalog.IsResult(catalog, typeId);
        var attributes = dynamic ? MutaplasmidStore.Attributes(world, catalog, itemId!.Value, typeId) : catalog.FittingAttributes(typeId);
        double? itemDamageBasis = dynamic
            ? attributes.GetValueOrDefault(DogmaAttributeId.EmDamage)
                + attributes.GetValueOrDefault(DogmaAttributeId.ExplosiveDamage)
                + attributes.GetValueOrDefault(DogmaAttributeId.KineticDamage)
                + attributes.GetValueOrDefault(DogmaAttributeId.ThermalDamage)
            : null;
        if (FighterDeckRules.StandupClass(attributes) is not null)
        {
            return Profile(catalog, typeId);
        }
        var required = InventoryDefinitions.RequiredSkills.Select(pair => (int)attributes.GetValueOrDefault(pair.Skill)).ToHashSet();
        var pilot = world.Pilots.Single(p => p.Id == pilotId);
        long shipId = controllerShipId ?? pilot.ActiveShipId;
        if (shipId == 0)
        {
            var basis = Profile(catalog, typeId, dynamic ? attributes : null) with { ItemDamageBasis = itemDamageBasis };
            return DroneRules.ApplySkills(basis, Skills(world, catalog, pilotId), required);
        }
        var key = new FitCacheKey(pilotId, shipId, dynamic ? itemId!.Value : -typeId);
        string? revision = world.FitRevision(pilotId);
        var fitted = world.CachedFit(key, revision);
        if (fitted is null)
        {
            var ship =
                shipId == pilot.ActiveShipId ? pilot.ActiveShip : world.Ships.SingleOrDefault(s => s.Id == shipId && s.OwnerId == pilotId);
            if (ship is null)
            {
                fitted = attributes.ToDictionary();
            }
            else
            {
                var calculation = FittingCalculation.Read(
                    world,
                    catalog,
                    pilot,
                    ship,
                    typeId,
                    ownerItemAttributes: dynamic ? attributes : null
                );
                fitted = calculation.Graph.Attributes(FittingCalculation.OwnerTargetId);
                if (catalog.RequireItem(typeId).GroupId == UtilityDroneRules.MiningGroup)
                {
                    fitted[DogmaAttributeId.MiningAmount] *=
                        calculation.Graph.Read(pilotId, DogmaAttributeId.MiningDroneAmountPercent) / DroneRules.BaseMiningAmountPercent;
                }
            }
            world.StageFit(key, revision, fitted);
        }
        var profile = Profile(catalog, typeId, fitted) with { ItemDamageBasis = itemDamageBasis };
        if (profile.FighterAttack is { } weapon)
        {
            // Pinned effects 6560, 6561 and 6563 apply fighter damage, light fighter speed and heavy fighter damage.
            double damageBonus = SkillMultiplier(HullBonusSkill.Fighters, DogmaAttributeId.SkillDamageBonus);
            float speedBonus = 1;
            if (FighterDeckRules.Class(fitted) == FighterClass.Heavy)
            {
                damageBonus *= SkillMultiplier(HullBonusSkill.HeavyFighters, DogmaAttributeId.SkillDamageBonus);
            }
            else
            {
                speedBonus = (float)SkillMultiplier(HullBonusSkill.LightFighters, DogmaAttributeId.LightFighterSpeedBonus);
            }
            var damage = weapon.Damage.Scale(damageBonus);
            return profile with
            {
                Damage = damage,
                FighterAttack = weapon with { Damage = damage },
                Salvo = profile.Salvo is { } salvo
                    ? salvo with
                    {
                        Warhead = salvo.Warhead with { Damage = salvo.Warhead.Damage.Scale(damageBonus) },
                    }
                    : null,
                MaximumSpeed = profile.MaximumSpeed * speedBonus,
                OrbitSpeed = profile.OrbitSpeed * speedBonus,
            };
        }
        if (profile.FighterGroup != 0)
        {
            double shield =
                profile.Defense.Shield * SkillMultiplier(HullBonusSkill.SupportFighters, DogmaAttributeId.SupportFighterShieldBonus);
            return profile with { Defense = profile.Defense with { Shield = shield } };
        }
        return UtilityDroneRules.ApplyGathering(
            DroneRules.ApplySkills(profile, Skills(world, catalog, pilotId), required),
            world.Settings.Resources
        );

        double SkillMultiplier(HullBonusSkill skill, DogmaAttributeId bonus) =>
            1
            + PilotSkillReader.OperationalLevel(world, catalog, pilotId, (int)skill)
                * catalog.FittingAttributes((int)skill).GetValueOrDefault(bonus)
                / 100;
    }

    internal static IReadOnlyDictionary<DroneSkill, int> Skills(WorldAction world, CatalogDbContext catalog, long pilotId) =>
        PilotSkillReader
            .Levels(world, catalog, pilotId, Enum.GetValues<DroneSkill>().Select(s => (int)s).ToArray())
            .ToDictionary(pair => (DroneSkill)pair.Key, pair => pair.Value);
}
