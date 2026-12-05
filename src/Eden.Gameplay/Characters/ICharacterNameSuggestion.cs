namespace Eden.Gameplay.Characters;

public interface ICharacterNameSuggestion
{
    /// <summary>
    /// Suggests globally unique character names based on faction, bloodline, and gender.
    /// Each suggestion is unique across ALL player characters AND ALL NPC characters.
    /// Returns names that pass <see cref="CharacterRules.ValidateName"/> and are not taken by any entity.
    /// </summary>
    /// <param name="bloodlineId">The character's bloodline ID.</param>
    /// <param name="genderId">The character's gender ID (0 or 1), or null to not filter by gender.</param>
    /// <param name="factionId">Optional faction ID to filter agents by. If null, derived from the bloodline's corporation.</param>
    /// <param name="count">Maximum number of suggestions to return.</param>
    IReadOnlyList<string> SuggestNames(int bloodlineId, int? genderId, int? factionId, int count);
}
