using Eden.Gameplay.Inventory;

namespace Eden.Gameplay.Characters;

// Build 3662168 paperdoll/common/state.pyj. These are the states Eden grants.
public enum CharacterAppearanceState
{
    CosmeticEdits = 0,
    Resculpt = 1,
}

public enum CharacterResculptCertificate
{
    // Build 3662168 inventorycommon.const, typeReSculptToken and typeBoundReSculptToken.
    Tradeable = 34132,
    Bound = 89956,
}

public sealed record CharacterAppearanceEdit(
    byte[] Appearance,
    byte[] Portrait,
    byte[]? PreviousAppearance,
    bool Full,
    int? GenderId,
    IReadOnlyList<long> ModifierResources,
    long? BackgroundResource
);

public sealed class CharacterApparelUnavailable(long typeId) : Exception
{
    public long TypeId { get; } = typeId;
}

public interface ICharacterAppearance
{
    CharacterAppearanceState State(long accountId, long pilotId);
    InventoryChange? ActivateResculpt(long accountId, long pilotId, long itemId);
    int Save(long accountId, long pilotId, CharacterAppearanceEdit edit);
}
