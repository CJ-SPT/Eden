using Eden.Gameplay.Dogma;
using Eden.Gameplay.Market;

namespace Eden.Gameplay.Combat;

public static class NpcBountyRules
{
    public static double BaseIsk(NpcRole role, IReadOnlyDictionary<DogmaAttributeId, double> attributes, NpcAnchorKind? anchor = null)
    {
        if (anchor is NpcAnchorKind kind && NpcPopulationRules.IsIncursionPatrol(kind))
        {
            return 0;
        }
        return NpcPopulationRules.AwardsBounty(role) ? attributes.GetValueOrDefault(DogmaAttributeId.EntityKillBounty) : 0;
    }

    public static long ToCents(double bounty, double ownerMultiplier)
    {
        if (!double.IsFinite(bounty) || bounty < 0)
        {
            throw new InvalidDataException("Invalid NPC bounty.");
        }
        if (!double.IsFinite(ownerMultiplier) || ownerMultiplier < 0)
        {
            throw new InvalidDataException("Invalid NPC bounty owner multiplier.");
        }
        return checked((long)Math.Round(bounty * ownerMultiplier * MarketDefinitions.CentsPerIsk, MidpointRounding.ToEven));
    }
}
