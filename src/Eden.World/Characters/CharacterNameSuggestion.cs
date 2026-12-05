using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using Eden.Data.Catalog;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Characters;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Characters;

[Injectable]
internal sealed class CharacterNameSuggestion(INpcDirectory directory, WorldDatabase database) : ICharacterNameSuggestion
{
    private const int MaxFirstNames = 25;
    private const int MaxLastNames = 25;

    public IReadOnlyList<string> SuggestNames(int bloodlineId, int? genderId, int? factionId, int count)
    {
        if (count <= 0)
        {
            return [];
        }

        // When the client only supplies bloodline (e.g. GetValidRandomName), derive the
        // faction from the bloodline's corporation so suggestions stay faction-appropriate.
        if (factionId is null)
        {
            factionId = ResolveFactionFromBloodline(bloodlineId);
        }

        var npcNames = directory.CharacterNames();

        // Collect matching agents: bloodline match, optional faction match.
        var matchingAgents = directory
            .Agents()
            .Where(a => a.BloodlineId == bloodlineId && (factionId is null || a.FactionId == factionId))
            .ToList();

        if (matchingAgents.Count == 0)
        {
            return [];
        }

        // Resolve agent -> character, filter by gender, collect name parts.
        List<string> firstNames = [];
        List<string> lastNames = [];
        HashSet<string> fullNames = [];

        foreach (var agent in matchingAgents)
        {
            var character = directory.Character(agent.Id);
            if (character is null)
            {
                continue;
            }
            if (genderId is { } g && character.Identity.Gender != g)
            {
                continue;
            }
            var name = character.Identity.Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            fullNames.Add(name);

            var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length >= 1)
            {
                firstNames.Add(parts[0]!);
            }
            if (parts.Length >= 2)
            {
                lastNames.Add(parts[^1]!);
            }
        }

        // Generate candidate combinations: full names + first+last cross-products.
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var full in fullNames)
        {
            candidates.Add(full);
        }
        foreach (var first in firstNames)
        {
            foreach (var last in lastNames)
            {
                var combined = first + ' ' + last;
                candidates.Add(combined);
            }
        }

        // Shuffle for variety so repeated randomize calls produce different results.
        var shuffled = candidates.OrderBy(_ => Random.Shared.Next()).ToList();

        // Filter: uniqueness against NPC names and player names, validate format.
        var suggestions = new List<string>(count);
        foreach (var candidate in shuffled)
        {
            if (suggestions.Count >= count)
            {
                break;
            }

            // Must not collide with any NPC name.
            if (npcNames.Contains(candidate))
            {
                continue;
            }

            // Must not collide with any existing player character name.
            bool playerTaken = WorldActionScope.Inspect(
                database,
                world => world.HasPilotName(candidate)
            );
            if (playerTaken)
            {
                continue;
            }

            // Must pass format validation (not taken by player; NPC check done above).
            if (CharacterRules.ValidateName(candidate, false) != CharacterNameResult.Available)
            {
                continue;
            }

            suggestions.Add(candidate);
        }

        return suggestions.ToImmutableArray();
    }

    /// <summary>
    /// Resolves the faction ID for a bloodline by looking up the bloodline's corporation
    /// in the catalog and reading that corporation's faction.
    /// </summary>
    private int? ResolveFactionFromBloodline(int bloodlineId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var bloodline = catalog.Read(CatalogData.Client.Bloodlines, (long)bloodlineId);
        var corporationId = bloodline?.CorporationID;
        if (corporationId is null)
        {
            return null;
        }
        var corporation = catalog.Read(CatalogData.Client.Npccorporations, (long)corporationId.Value);
        return corporation?.FactionID is long faction ? (int?)faction : null;
    }
}
