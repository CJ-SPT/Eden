using System.Collections.Immutable;
using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.World.Catalog;

namespace Eden.World.Combat.Npcs;

internal static class NpcBountyCatalog
{
    private static readonly CatalogDefinition<ImmutableDictionary<int, double>?> s_ownerMultipliers = new(
        "npc-bounty-owner-multipliers",
        LoadOwnerMultipliers,
        Estimate: owners => 96 + (owners?.Count ?? 0) * 48L
    );

    internal static long BaseCents(
        CatalogDbContext catalog,
        int npcTypeId,
        int ownerId,
        NpcRole role,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        NpcAnchorKind? anchor = null
    )
    {
        double bounty = NpcBountyRules.BaseIsk(role, attributes, anchor);
        var ownerMultipliers = bounty > 0 && double.IsFinite(bounty) ? catalog.Definition(s_ownerMultipliers, npcTypeId) : null;
        // Build 3662168's npcs.client.components.entity_bounty uses the actual owner ID when the component is present.
        return NpcBountyRules.ToCents(bounty, ownerMultipliers?.GetValueOrDefault(ownerId) ?? 1);
    }

    private static ImmutableDictionary<int, double>? LoadOwnerMultipliers(CatalogDbContext catalog, int typeId)
    {
        var components = catalog.Read(CatalogData.Client.Spacecomponentsbytype, (long)typeId);
        if (components is null || !components.TryGetValue("entityBounty", out var component))
        {
            return null;
        }
        if (component.GetValueOrDefault("bountyMultipliersByOwner") is not ClientSpacecomponentsbytypeValueValueChoiceMap map)
        {
            throw new InvalidDataException($"NPC type {typeId} has no bounty owner multiplier map.");
        }

        var multipliers = ImmutableDictionary.CreateBuilder<int, double>();
        foreach (var (key, entry) in map.Value)
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out int ownerId) || multipliers.ContainsKey(ownerId))
            {
                throw new InvalidDataException($"NPC type {typeId} has an invalid bounty owner ID '{key}'.");
            }
            double multiplier = entry switch
            {
                ClientSpacecomponentsbytypeValueValueMapValueChoiceDataLong amount => amount.Value,
                ClientSpacecomponentsbytypeValueValueMapValueChoiceDataDouble amount => amount.Value,
                _ => double.NaN,
            };
            if (!double.IsFinite(multiplier) || multiplier < 0)
            {
                throw new InvalidDataException($"NPC type {typeId} has an invalid bounty multiplier for owner {ownerId}.");
            }
            multipliers.Add(ownerId, multiplier);
        }
        return multipliers.ToImmutable();
    }
}
