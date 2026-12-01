using System.Globalization;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable]
internal sealed class PilotImplantStore(WorldDatabase database, PilotTrainingStore training, TimeProvider clock) : IPilotImplants
{
    internal static SavedPilotImplant[] ActiveImplants(WorldAction world, long pilotId)
    {
        var body = world.Filter<SavedJumpClone>(clone => clone.PilotId == pilotId && clone.Active).SingleOrDefault();
        return body is null
            ? []
            : world.Filter<SavedPilotImplant>(implant => implant.CloneId == body.Id).OrderBy(implant => implant.Slot).ToArray();
    }

    internal static SavedPilotImplant[] ActiveImplants(WorldDbContext world, long pilotId)
    {
        var body = world.Set<SavedJumpClone>().SingleOrDefault(clone => clone.PilotId == pilotId && clone.Active);
        return body is null
            ? []
            : world.Set<SavedPilotImplant>().Where(implant => implant.CloneId == body.Id).OrderBy(implant => implant.Slot).ToArray();
    }

    internal static ImplantSnapshot Read(WorldAction world, long pilotId)
    {
        var basis = PilotCharacterSheetStore.ReadAttributes(world, pilotId).Attributes;
        var implants = ActiveImplants(world, pilotId).Select(i => i.Snapshot()).ToArray();
        return new(implants, ImplantRules.Effective(basis, implants))
        {
            Revision = world.Set<SavedImplantState>().Find(pilotId)?.Revision ?? 0,
        };
    }

    public ImplantSnapshot Read(long pilotId)
    {
        using var phase = Eden.Infrastructure.Diagnostics.SessionPerformance.Phase("read.implants");
        if (LiveReadModels.Find(database.Path) is { } resident)
        {
            return resident.Learning(pilotId).Implants;
        }
        return WorldActionScope.Inspect(database, world => Read(world, pilotId), consistentFileRead: true);
    }

    public bool HasFittingEffects(IReadOnlyCollection<int> typeIds)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return typeIds.Any(typeId =>
            catalog.FittingType(typeId) is { } type
            && type.GroupId != ImplantRules.LearningGroup
            && ImplantCatalog.Modifiers(catalog, typeId).Count > 0
        );
    }

    private static ImplantProfile Profile(CatalogDbContext catalog, InventoryItem item)
    {
        var type = catalog.Read(CatalogData.Client.Types, (long)item.TypeId);
        var effects = catalog.Read(CatalogData.Client.Typedogma, (long)item.TypeId)?.DogmaEffects;
        if (item.CategoryId != (int)InventoryCategory.Implant || type?.Published != 1 || effects is null)
        {
            throw new InvalidDataException("Only published implants with a supported effect profile can be installed.");
        }
        var attributes = catalog.FittingAttributes(item.TypeId);
        double slot = attributes.GetValueOrDefault(DogmaAttributeId.ImplantSlot);
        if (slot is < 1 or > ImplantRules.MaximumSlot || slot != Math.Truncate(slot))
        {
            throw new InvalidDataException("Invalid implant slot.");
        }
        (DogmaAttributeId BonusAttribute, DogmaAttributeId CharacterAttribute)[] bonuses =
        [
            (DogmaAttributeId.CharismaBonus, DogmaAttributeId.Charisma),
            (DogmaAttributeId.IntelligenceBonus, DogmaAttributeId.Intelligence),
            (DogmaAttributeId.MemoryBonus, DogmaAttributeId.Memory),
            (DogmaAttributeId.PerceptionBonus, DogmaAttributeId.Perception),
            (DogmaAttributeId.WillpowerBonus, DogmaAttributeId.Willpower),
        ];
        var nonzero = bonuses.Where(a => attributes.GetValueOrDefault(a.BonusAttribute) != 0).ToArray();
        if (nonzero.Length > 1 || (nonzero.Length == 1 && slot > 5))
        {
            throw new InvalidDataException("Invalid implant attribute bonus.");
        }
        int bonus = 0;
        DogmaAttributeId? characterAttribute = null;
        if (nonzero.Length == 1)
        {
            double value = attributes[nonzero[0].BonusAttribute];
            if (!double.IsFinite(value) || value != Math.Truncate(value) || value is < 1 or > ImplantRules.MaximumLearningBonus)
            {
                throw new InvalidDataException("Invalid implant attribute bonus.");
            }
            bonus = checked((int)value);
            characterAttribute = nonzero[0].CharacterAttribute;
        }
        if (item.GroupId == ImplantRules.LearningGroup && (nonzero.Length != 1 || !ImplantCatalog.IsLearningEffects(effects.Value)))
        {
            throw new InvalidDataException("Invalid learning implant profile.");
        }
        if (item.GroupId != ImplantRules.LearningGroup && !ImplantCatalog.Supported(catalog, item.TypeId, attributes))
        {
            throw new InvalidDataException("This implant has unsupported dogma effects.");
        }
        return new(item.TypeId, checked((int)slot), characterAttribute, bonus);
    }

    internal static void Requirements(WorldAction world, CatalogDbContext catalog, Pilot pilot, int typeId, long now)
    {
        var attributes = catalog.FittingAttributes(typeId);
        var alpha =
            pilot.Account.GradeAt(now) == AccountCloneGrade.Alpha
                ? catalog
                    .Require(CatalogData.Client.Clonegrades, pilot.RaceId.ToString(CultureInfo.InvariantCulture))
                    .Skills!.Value.ToDictionary(s => s.TypeID!.Value, s => s.Level!.Value)
                : null;
        List<TrainingTarget> requirements = [];
        Dictionary<int, int> levels = [];
        foreach (var (skillAttribute, levelAttribute) in InventoryDefinitions.RequiredSkills)
        {
            double skill = attributes.GetValueOrDefault(skillAttribute);
            if (skill == 0)
            {
                continue;
            }
            double required = attributes.GetValueOrDefault(levelAttribute);
            if (
                skill is < 1 or > int.MaxValue
                || skill != Math.Truncate(skill)
                || required is < 1 or > 5
                || required != Math.Truncate(required)
            )
            {
                throw new InvalidDataException("Invalid augmentation skill requirement.");
            }
            int type = checked((int)skill);
            requirements.Add(new(type, checked((int)required)));
            levels[type] = PilotSkillReader.Level(world, catalog, pilot.Id, type);
        }
        ImplantRules.CheckSkills(requirements, levels, alpha?.ToDictionary(p => checked((int)p.Key), p => checked((int)p.Value)));
    }

    public ImplantChange Install(long pilotId, long itemId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Filter<Pilot>(p => p.Id == pilotId).Single();
        var item =
            InventoryPersistence.OwnedStack(world, pilotId, itemId)
            ?? throw new InvalidDataException("That implant does not belong to you.");
        var ship = pilot.ActiveShip;
        if (
            !(
                (item.LocationId == ship.Id && item.FlagId == (int)InventoryFlag.Cargo)
                || (ship.Position is null && item.LocationId == ship.DockedLocationId && item.FlagId == (int)InventoryFlag.Hangar)
            )
            || item.Quantity < 1
            || item.Singleton
        )
        {
            throw new InvalidDataException("Select an implant in your current cargo or docked station hangar.");
        }
        var previous = PilotInventoryStore.Read(catalog, item);
        var profile = Profile(catalog, previous);
        ImplantRules.Check(profile, Read(world, pilotId).Implants);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var state = training.ChangeAttributes(
            world,
            pilotId,
            () =>
            {
                Requirements(world, catalog, pilot, item.TypeId, now);
                var body =
                    world.Filter<SavedJumpClone>(c => c.PilotId == pilotId && c.Active).SingleOrDefault()
                    ?? world.Add(new SavedJumpClone { PilotId = pilotId, Active = true }).Entity;
                world.SaveChanges();
                long installedId = item.Quantity == 1 ? item.Id : world.NextItemId();
                item.Quantity--;
                if (item.Quantity == 0)
                {
                    world.Remove(item);
                }
                world.Add(
                    new SavedPilotImplant
                    {
                        ItemId = installedId,
                        CloneId = body.Id,
                        TypeId = profile.TypeId,
                        Slot = profile.Slot,
                        Attribute = profile.Attribute ?? ImplantRules.NoCharacterAttribute,
                        Bonus = profile.Bonus,
                    }
                );
            },
            effectiveTime: now
        );
        var snapshot = Read(world, pilotId);
        transaction.Commit();
        return new(snapshot, state, [new(previous with { Quantity = item.Quantity }, previous)]);
    }

    public ImplantChange Destroy(long pilotId, long itemId)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        var item =
            ActiveImplants(world, pilotId).SingleOrDefault(implant => implant.ItemId == itemId)
            ?? throw new InvalidDataException("That implant is not installed in your active clone.");
        var state = training.ChangeAttributes(world, pilotId, () => world.Remove(item));
        var snapshot = Read(world, pilotId);
        transaction.Commit();
        return new(snapshot, state, []);
    }
}
