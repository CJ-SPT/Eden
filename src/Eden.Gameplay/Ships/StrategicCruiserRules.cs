using Eden.Gameplay.Dogma;
using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Ships;

public sealed record SubsystemDefinition(int HullTypeId, int Slot);

public sealed record FittedSubsystem(long ItemId, int TypeId, int Slot);

public enum StrategicSubsystemGroup
{
    Defensive = 954,
    Offensive = 956,
    Propulsion = 957,
    Core = 958,
}

public static class StrategicCruiserRules
{
    // Pinned category 32, effects 3772–3774 and dogma slot/hardpoint attributes.
    public const int SubsystemEffect = 3772;
    public const int HardpointModifierEffect = 3773;
    public const int SlotModifierEffect = 3774;
    public const int RequiredSubsystems = 4;
    public const DogmaAttributeId SlotAttribute = (DogmaAttributeId)1366;
    public const DogmaAttributeId HullTypeAttribute = (DogmaAttributeId)1380;

    public static IReadOnlyList<(DogmaAttributeId Target, DogmaAttributeId Source)> LayoutModifiers { get; } =
    [
        (DogmaAttributeId.TurretSlotsLeft, (DogmaAttributeId)1368),
        (DogmaAttributeId.LauncherSlotsLeft, (DogmaAttributeId)1369),
        (DogmaAttributeId.HighSlots, (DogmaAttributeId)1374),
        (DogmaAttributeId.MediumSlots, (DogmaAttributeId)1375),
        (DogmaAttributeId.LowSlots, (DogmaAttributeId)1376),
    ];

    public static SubsystemDefinition? Define(int group, int hullType, int slot) =>
        ((StrategicSubsystemGroup)group, (InventoryFlag)slot) switch
        {

            (StrategicSubsystemGroup.Core, InventoryFlag.SubsystemSlot0)
            or
            (StrategicSubsystemGroup.Defensive, InventoryFlag.SubsystemSlot1)
            or
            (StrategicSubsystemGroup.Offensive, InventoryFlag.SubsystemSlot2)
            or (StrategicSubsystemGroup.Propulsion, InventoryFlag.SubsystemSlot3) when hullType > 0 => new(hullType, slot),
            _ => null,
        };

    public static bool Complete(IEnumerable<SubsystemDefinition> subsystems) =>
        subsystems.Select(part => part.Slot).Distinct().Count() == RequiredSubsystems;
}
