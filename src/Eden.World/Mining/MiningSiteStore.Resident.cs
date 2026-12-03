using Eden.Data.World.Mining;
using Eden.Gameplay.Mining;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime.Economy;

namespace Eden.World.Mining;

internal sealed partial class MiningSiteStore
{
    internal static void Collected(WorldAction world, long depositId, long now)
    {
        if (!MiningSiteRules.IsDeposit(depositId) || world.Set<SavedMiningDeposit>().Find(depositId) is not { } member)
        {
            return;
        }
        var members = world.Filter<SavedMiningDeposit>(d => d.SiteId == member.SiteId).ToArray();
        if (!members.Any(d => world.Set<WorldAsteroid>().Find(d.Id)?.Quantity > 0))
        {
            var site = world.Set<SavedMiningSite>().Find(member.SiteId)!;
            if (site.ReplaceAt is null)
            {
                Retire(world, site, now);
            }
        }
    }

    private static void Retire(WorldAction world, SavedMiningSite site, long now)
    {
        long delay = site.Family switch
        {
            MiningFamily.Ice => MiningSiteRules.IceReplacementDelay,
            MiningFamily.Bulwark => MiningSiteRules.BulwarkReplacementDelay,
            _ => MiningSiteRules.ReplacementDelay,
        };
        site.ReplaceAt = checked(now + delay);
        if (site.Family == MiningFamily.Ice)
        {
            IncursionRoamingPopulation.RetireIce(world, site.Id, now);
        }
        Eden.World.Exploration.CombatAnomalyStore.RetireGuarded(world, site.Id, now);
        var members = world.Filter<SavedMiningDeposit>(d => d.SiteId == site.Id).ToArray();
        world.RemoveRange(members.Select(d => world.Set<WorldAsteroid>().Find(d.Id)).OfType<WorldAsteroid>());
        world.RemoveRange(members);
    }
}
