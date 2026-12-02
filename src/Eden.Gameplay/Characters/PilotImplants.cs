using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Skills;

namespace Eden.Gameplay.Characters;

public sealed record ImplantProfile(int TypeId, int Slot, DogmaAttributeId? Attribute, int Bonus);

public sealed record InstalledImplant(long ItemId, long CloneId, ImplantProfile Profile);

public sealed record ImplantSnapshot(IReadOnlyList<InstalledImplant> Implants, CharacterAttributes Attributes)
{
    public long Revision { get; init; }
}

public sealed record ImplantChange(ImplantSnapshot Snapshot, TrainingState Training, IReadOnlyList<InventoryChange> Changes)
{
    public CapsuleTypeChange? Capsule { get; init; }
}

public sealed record CapsuleTypeChange(long ShipId, int TypeId, string Name);

public sealed record ImplantDogmaBonus(int TypeId, PassiveModifier Modifier, double Value);

public interface IPilotImplants
{
    ImplantSnapshot Read(long pilotId);
    IReadOnlyList<ImplantDogmaBonus> DogmaBonuses(long pilotId);
    bool HasFittingEffects(IReadOnlyCollection<int> typeIds);
    ImplantChange Install(long pilotId, long itemId);
    ImplantChange Destroy(long pilotId, long itemId);
}

public static class ImplantRules
{
    // Build 3662168: Cybernetic group 300 and Cyber Learning group 745.
    public const int CyberimplantGroup = 300;
    public const int LearningGroup = 745;
    public const int MaximumLearningBonus = 5;
    public const int MaximumSlot = 10;

    // Build 3662168: AU-79 uses its own permanent slot, outside the physical 1–10 slots.
    public const int AuroralType = 33329;
    public const int AuroralSlot = 79;
    public const DogmaAttributeId NoCharacterAttribute = (DogmaAttributeId)0;

    public static DogmaAttributeId AttributeForSlot(int slot) =>
        slot switch
        {
            1 => DogmaAttributeId.Perception,
            2 => DogmaAttributeId.Memory,
            3 => DogmaAttributeId.Willpower,
            4 => DogmaAttributeId.Intelligence,
            5 => DogmaAttributeId.Charisma,
            _ => throw new InvalidDataException("Unsupported learning implant slot."),
        };

    public static void Check(ImplantProfile profile, IEnumerable<InstalledImplant> installed)
    {
        if (profile.TypeId == AuroralType ? profile.Slot != AuroralSlot : profile.Slot is < 1 or > MaximumSlot)
        {
            throw new InvalidDataException("Unsupported implant slot.");
        }
        if (profile.Attribute is { } attribute)
        {
            if (profile.Slot > 5 || attribute != AttributeForSlot(profile.Slot) || profile.Bonus is < 1 or > MaximumLearningBonus)
            {
                throw new InvalidDataException("Unsupported learning implant profile.");
            }
        }
        else if (profile.Bonus != 0)
        {
            throw new InvalidDataException("Unsupported implant attribute bonus.");
        }
        if (installed.Any(i => i.Profile.Slot == profile.Slot))
        {
            throw new InvalidDataException("An implant already occupies that slot. Unplugging it will destroy it.");
        }
    }

    public static void CheckSkills(
        IReadOnlyList<TrainingTarget> requirements,
        IReadOnlyDictionary<int, int> trained,
        IReadOnlyDictionary<int, int>? alphaCaps
    )
    {
        foreach (var requirement in requirements)
        {
            int level = trained.GetValueOrDefault(requirement.TypeId);
            if (alphaCaps is not null)
            {
                level = Math.Min(level, alphaCaps.GetValueOrDefault(requirement.TypeId));
            }
            if (requirement.Level is < 1 or > 5 || level < requirement.Level)
            {
                throw new InvalidDataException("Your effective skills and account status do not meet this item's requirements.");
            }
        }
    }

    public static CharacterAttributes Effective(CharacterAttributes basis, IEnumerable<InstalledImplant> implants)
    {
        var bonuses = implants
            .Select(i => (Implant: i, Attribute: i.Profile.Attribute))
            .Where(i => i.Attribute.HasValue)
            .GroupBy(i => i.Attribute.GetValueOrDefault())
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Implant.Profile.Bonus));
        return new(
            checked(basis.Intelligence + bonuses.GetValueOrDefault(DogmaAttributeId.Intelligence)),
            checked(basis.Memory + bonuses.GetValueOrDefault(DogmaAttributeId.Memory)),
            checked(basis.Charisma + bonuses.GetValueOrDefault(DogmaAttributeId.Charisma)),
            checked(basis.Perception + bonuses.GetValueOrDefault(DogmaAttributeId.Perception)),
            checked(basis.Willpower + bonuses.GetValueOrDefault(DogmaAttributeId.Willpower))
        );
    }
}
