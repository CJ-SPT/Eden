using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Sovereignty;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Sovereignty;

internal readonly record struct SovereigntyAttackLinks(bool Covered, bool DefenderScoring, bool ManualAllianceLink);

internal sealed partial class PilotEntosisStore
{
    internal SovereigntyAttackLinks AttackLinks(
        WorldAction world,
        CatalogDbContext catalog,
        SovereigntyAttackObjective source,
        int system,
        long grid,
        int alliance,
        long now,
        long? continuingModuleId = null
    )
    {
        bool needsCredit = grid != source.HubId && world.Set<SavedSovereigntyCampaignCredit>().Find(source.HubId, alliance) is null;
        bool covered = false;
        bool defended = false;
        bool manual = false;
        bool continuing = false;
        foreach (var cycle in LiveGridLinks(world, catalog, system, grid, now))
        {
            if (cycle.AllianceId == source.AllianceId)
            {
                defended |= cycle.WarmupUntil <= now;
            }
            else if (cycle.AllianceId == alliance)
            {
                continuing |= cycle.ModuleId == continuingModuleId;
                if (CoversGrid(cycle, now))
                {
                    // A manual campaign link alone cannot earn this alliance an autonomous victory credit.
                    bool canCover = !needsCredit || HasBotScoringLease(cycle.ModuleId);
                    covered |= canCover;
                    manual |= !canCover;
                }
            }
        }
        return new(covered && !continuing, defended, manual);
    }

    internal static IEnumerable<SovereigntyEntosisTarget> AttackTargets(WorldAction world, SavedSovereigntyClaim claim, long now)
    {
        if (
            world.Set<SavedSovereigntyConflict>().Find(claim.SystemId) is { Phase: SovereigntyPhase.Campaign } conflict
            && conflict.HubId == claim.HubId
            && conflict.DefenderAllianceId == claim.AllianceId
        )
        {
            return CampaignTargets(world, claim);
        }
        return AttackTargetAdmitted(world, claim, claim.SystemId, claim.HubId, now) ? [new(claim.SystemId, claim.HubId, false)] : [];
    }

    internal static bool AttackTargetAdmitted(WorldAction world, SavedSovereigntyClaim claim, int system, long id, long now)
    {
        if (
            world.Set<SavedSovereigntyConflict>().Find(claim.SystemId) is not { } conflict
            || conflict.HubId != claim.HubId
            || conflict.DefenderAllianceId != claim.AllianceId
            || Target(world, system, id) is not { } target
            || !Admits(world, target, now)
        )
        {
            return false;
        }
        return world.Set<SavedSovereigntyNode>().Find(id) is { } node
            ? node.SourceSystemId == claim.SystemId && node.HubId == claim.HubId && node.AllianceId == claim.AllianceId
            : id == claim.HubId && system == claim.SystemId;
    }

    internal static long AttackDuration(
        WorldAction world,
        CatalogDbContext catalog,
        SavedSovereigntyClaim claim,
        SovereigntyEntosisTarget target
    )
    {
        var conflict = world.Set<SavedSovereigntyConflict>().Find(claim.SystemId)!;
        var node = target.CommandNode ? world.Set<SavedSovereigntyNode>().Find(target.Id)! : null;
        double distance = node is null ? conflict.Value : node.Value + 1;
        double multiplier = node is null ? conflict.AppliedAdm : conflict.CampaignAdm;
        return (long)Math.Ceiling(EntosisCatalog.Defense(catalog, target.CommandNode).Duration * distance * multiplier);
    }

    internal static bool AttackCanWarmUp(WorldAction world, int source, long target, long now, long leadTime) =>
        world.Set<SavedSovereigntyConflict>().Find(source) is { } conflict
        && (target != conflict.HubId || conflict.Value < 1 || Window(world, conflict, now).EndsAt - now > leadTime);
}
