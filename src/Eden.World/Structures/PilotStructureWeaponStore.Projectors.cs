using Eden.Data.World.Combat;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;

namespace Eden.World.Structures;

internal sealed partial class PilotStructureWeaponStore
{
    private static StructureWeaponActivation ArmProjector(
        WorldAction world,
        CatalogDbContext catalog,
        StructureControlToken token,
        SavedStructure source,
        OwnedItem item,
        StructureEquipmentProfile profile,
        StructureFittingState fit,
        DogmaEffect effect,
        SpacePosition point,
        long now
    )
    {
        var module = AreaWeaponRules.Define(item.Id, item.TypeId, profile.GroupId, effect, fit.Equipment[item.Id]);
        if (module.Kind != AreaWeaponKind.StructureProjector)
        {
            throw new InvalidDataException("Choose a fitted Standup burst projector.");
        }
        double security = CrimewatchPersistence.Security(catalog, source.SystemId);
        if (security >= StructureRules.HighSecurityBoundary || effect == DogmaEffect.ProjectorBubble && security > 0)
        {
            throw new InvalidDataException("This Standup burst projector cannot operate in this security class.");
        }
        var origin = StructureCombatTargets.Position(source);
        double distance = origin.DistanceTo(point);
        if (!double.IsFinite(distance) || distance > module.Range)
        {
            throw new InvalidDataException("Choose a finite point within the Standup burst projector's range.");
        }
        double capacitor = StructureEnergy.Read(world, source.Id, fit.Attributes, now).Charge - module.CapacitorNeed;
        if (capacitor < 0)
        {
            throw new InvalidDataException("The structure has insufficient capacitor for the Standup burst projector.");
        }
        long ready = StructureWeaponRules.ReadyAt(module.Duration, now);
        StructureEnergy.Write(world, source.Id, capacitor, now);
        SaveSuperweapon(world, token, source, module, origin, point, now);
        return new(
            new(item.Id, 0, item.TypeId, now, ready, module.Duration, 0, Effect: effect, Aim: point),
            null,
            AreaCapacitor: capacitor
        );
    }

    private static StructureWeaponActivation ArmArcingVorton(
        WorldAction world,
        CatalogDbContext catalog,
        StructureControlToken token,
        SavedStructure source,
        OwnedItem item,
        StructureTarget target,
        StructureFittingState fit,
        long now
    )
    {
        if (CrimewatchPersistence.Security(catalog, source.SystemId) >= StructureRules.HighSecurityBoundary)
        {
            throw new InvalidDataException("The Standup Arcing Vorton Projector cannot operate in high-security space.");
        }
        if (
            target.Kind is not (StructureTargetKind.Pilot or StructureTargetKind.Npc)
            || catalog.FittingAttributes(target.TypeId).GetValueOrDefault(DogmaAttributeId.IsCapitalSize) <= 0
        )
        {
            throw new InvalidDataException("Select a locked capital ship for the Standup Arcing Vorton Projector.");
        }
        var attributes = fit.Equipment[item.Id];
        int level = PilotSkillReader.Level(world, catalog, token.PilotId, StructureWeaponRules.DoomsdayOperationSkill);
        double bonus = catalog
            .FittingAttributes(StructureWeaponRules.DoomsdayOperationSkill)
            .GetValueOrDefault(StructureWeaponRules.DoomsdaySkillBonus);
        double duration =
            attributes.GetValueOrDefault(DogmaAttributeId.Duration) * StructureWeaponRules.CapacitorCostMultiplier(level, bonus);
        var module = StructureWeaponRules.ArcingVorton(item.Id, item.TypeId, attributes, duration);
        double capacitor = StructureEnergy.Read(world, source.Id, fit.Attributes, now).Charge - module.CapacitorNeed;
        if (capacitor < 0)
        {
            throw new InvalidDataException("The structure has insufficient capacitor for the Standup Arcing Vorton Projector.");
        }
        long ready = StructureWeaponRules.ReadyAt(module.Duration, now);
        var attacker = PilotInteractionHistoryStore.Player(world, world.Pilots.Find(token.PilotId)!, source.Id, item.TypeId) with
        {
            ShipTypeId = source.TypeId,
            CorporationId = source.CorporationId,
        };
        StructureEnergy.Write(world, source.Id, capacitor, now);
        SaveSuperweapon(world, token, source, module, StructureCombatTargets.Position(source), target.Position, now, target.Id, attacker);
        return new(new(item.Id, target.Id, item.TypeId, now, ready, duration, 0, Effect: module.Effect), null, AreaCapacitor: capacitor);
    }

    private static void SaveSuperweapon(
        WorldAction world,
        StructureControlToken token,
        SavedStructure source,
        AreaWeaponProfile module,
        SpacePosition origin,
        SpacePosition point,
        long now,
        long target = 0,
        Eden.Gameplay.Characters.CombatParty? attacker = null
    )
    {
        SavedAreaWeapon row = new()
        {
            Id = world.Next("SavedAreaWeapon", AreaWeaponRules.FirstFlightId),
            PilotId = token.PilotId,
            SourceShipId = source.Id,
            ModuleId = module.ItemId,
            SystemId = source.SystemId,
        };
        row.Save(
            new(
                module,
                null,
                origin,
                SpacePosition.Zero,
                point,
                now,
                AreaWeaponRules.Deadline(now, module.Delay),
                target,
                Attacker: attacker
            )
        );
        world.Add(row);
    }
}
