using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace Eden.Gameplay.Characters;

// Build 3662168 gatekeeper/const.pyj declares these two diagnostic test IDs.
public enum CharacterQaCohort
{
    ComicSans = 1,
    PinkTest = 2,
}

public sealed record CharacterQaCohortAssignment(long AccountId, long PilotId, ImmutableArray<CharacterQaCohort> Cohorts);

public sealed class CharacterQaCohortOptions
{
    public static CharacterQaCohortOptions Disabled { get; } = new([]);

    private readonly FrozenDictionary<(long Account, long Pilot), ImmutableArray<CharacterQaCohort>> _assignments;

    public CharacterQaCohortOptions(IEnumerable<CharacterQaCohortAssignment> assignments)
    {
        Dictionary<(long, long), ImmutableArray<CharacterQaCohort>> validated = [];
        foreach (var assignment in assignments)
        {
            if (
                assignment is null
                || assignment.AccountId <= 0
                || assignment.PilotId <= 0
                || assignment.Cohorts.IsDefaultOrEmpty
                || assignment.Cohorts.Any(cohort => !Enum.IsDefined(cohort))
                || !validated.TryAdd((assignment.AccountId, assignment.PilotId), assignment.Cohorts.Distinct().Order().ToImmutableArray())
            )
            {
                throw new InvalidDataException("Assign known QA cohorts to a positive account and character once per character.");
            }
        }
        _assignments = validated.ToFrozenDictionary();
    }

    public bool Enabled => _assignments.Count > 0;

    public ImmutableArray<CharacterQaCohort> Find(long accountId, long pilotId) => _assignments.GetValueOrDefault((accountId, pilotId), []);

    public static CharacterQaCohortOptions Read(string? json) =>
        string.IsNullOrWhiteSpace(json)
            ? Disabled
            : new(
                JsonSerializer.Deserialize<CharacterQaCohortAssignment[]>(json)
                    ?? throw new InvalidDataException("Supply a list of character QA cohort assignments.")
            );
}

public interface IPilotQaCohorts
{
    ImmutableArray<CharacterQaCohort>? Read(long accountId, long pilotId);
}
