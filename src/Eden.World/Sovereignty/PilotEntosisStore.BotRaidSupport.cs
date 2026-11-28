using Eden.Data.World.Alliances;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.World.Capsuleers;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Sovereignty;

internal sealed record SovereigntyRaidScreen(
    SovereigntyEntosisTarget Target,
    RegionalRaidSupport Support,
    double ClaimProgress,
    double TargetProgress
);

internal sealed partial class PilotEntosisStore
{
    internal IEnumerable<SovereigntyRaidScreen> RaidScreenTargets(WorldAction world, CatalogDbContext catalog, int alliance, long now)
    {
        if (!RaidScreensEnabled(world) || LiveWorld.Find(world.WorldPath) is not { } live)
        {
            yield break;
        }

        // Start with actual paid combatants and look up only their expedition checkpoints.
        var cycles = world
            .Filter<SavedEntosisCycle>(cycle =>
                cycle.AllianceId == alliance
                && cycle.Contributing
                && cycle.StartedAt <= now
                && cycle.WarmupUntil <= now
                && cycle.EndsAt > now
            )
            .AsEnumerable()
            .OrderBy(cycle => cycle.PilotId)
            .ThenBy(cycle => cycle.ModuleId);
        HashSet<long> covered = [];
        foreach (var cycle in cycles)
        {
            if (
                covered.Contains(cycle.HubId)
                || !HasBotScoringLease(cycle.ModuleId)
                || !CanScore(cycle.ModuleId)
                || RaidAssignment(world, live, alliance, cycle.PilotId, cycle.ShipId, cycle.ModuleId, cycle.SystemId, cycle.HubId)
                    is not { } source
                || RaidScreenConflict(world, source, cycle.SystemId, cycle.HubId, now) is not { } conflict
                || Target(world, cycle.SystemId, cycle.HubId) is not { } target
                || !Valid(world, catalog, cycle, target)
                || !LiveGridLinks(world, catalog, cycle.SystemId, cycle.HubId, now, source.AllianceId).Any(link => link.WarmupUntil <= now)
            )
            {
                continue;
            }

            var node = world.Set<SavedSovereigntyNode>().Find(cycle.HubId);
            covered.Add(cycle.HubId);
            yield return new(
                new(cycle.SystemId, cycle.HubId, node is not null),
                new(alliance, source, cycle.PilotId, cycle.ShipId, cycle.ModuleId),
                node is null ? conflict.Value : conflict.DefenderPoints / (double)SovereigntyWarfareRules.MaximumDefenderPoints,
                node?.Value ?? conflict.Value
            );
        }
    }

    internal bool CanContinueRaidScreen(WorldAction world, RegionalRaidSupport support, int system, long grid, long now) =>
        RaidScreensEnabled(world)
        && LiveWorld.Find(world.WorldPath) is { } live
        && RaidAssignment(world, live, support.AllianceId, support.PilotId, support.ShipId, support.ModuleId, system, grid)
            == support.Source
        && RaidScreenConflict(world, support.Source, system, grid, now) is not null;

    internal long[] VisibleRaidDefenders(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        long grid,
        int defender,
        long now,
        IReadOnlyList<PilotSighting> visible
    ) =>
        visible.Count == 0
            ? []
            : LiveGridLinks(world, catalog, system, grid, now, defender)
                .Where(cycle =>
                    cycle.WarmupUntil <= now && visible.Any(contact => contact.ShipId == cycle.ShipId && contact.PilotId == cycle.PilotId)
                )
                .Select(cycle => cycle.ShipId)
                .Distinct()
                .ToArray();

    private static bool RaidScreensEnabled(WorldAction world) =>
        world.Settings.Capsuleers is { RegionalConflicts: true, NewSovereigntyClaims: true };

    private static SovereigntyAttackObjective? RaidAssignment(
        WorldAction world,
        LiveWorld live,
        int alliance,
        long pilotId,
        long ship,
        long module,
        int system,
        long grid
    )
    {
        if (
            HaulerCheckpoint.Read(world, live, pilotId)
                is not { SovereigntyExpedition: { Duty: SovereigntyDuty.Attack, Returning: false } raid } work
            || raid.Attack is not { } source
            || source.AllianceId == alliance
            || raid.AllianceId != alliance
            || raid.TargetSystemId != system
            || raid.HubId != grid
            || raid.ModuleId != module
            || work.ShipId != ship
            || world.Set<SavedCapsuleerAgent>().Find(pilotId) is null
            || world.Set<SavedCapsuleerSuspension>().Find(pilotId) is not null
            || world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShipId != ship
            || pilot.ActiveShip.Position?.SystemId != system
            || pilot.CorporationId != raid.CorporationId
            || world.Set<SavedCorporation>().Find(raid.CorporationId) is not { ClosedAt: null }
            || CapsuleerAlliances.SovereigntyExecutorAlliance(world, raid.CorporationId) != alliance
            || raid.HomeSystemId is not int home
            || world.Set<SavedSovereigntyClaim>().Find(home)?.AllianceId != alliance
            || world.Set<ShipLoss>().Find(ship) is not null
            || world.Set<OwnedItem>().Find(module) is not { Online: true, Singleton: true } link
            || link.OwnerId != pilotId
            || link.LocationId != ship
            || !InventoryDefinitions.IsHighSlot(link.FlagId)
        )
        {
            return null;
        }
        return source;
    }

    private static SavedSovereigntyConflict? RaidScreenConflict(
        WorldAction world,
        SovereigntyAttackObjective source,
        int system,
        long grid,
        long now
    ) =>
        world.Set<SavedSovereigntyClaim>().Find(source.SystemId) is { } claim
        && claim.HubId == source.HubId
        && claim.AllianceId == source.AllianceId
        && world.Set<SavedAlliance>().Find(source.AllianceId) is { ClosedAt: null }
        && AttackTargetAdmitted(world, claim, system, grid, now)
            ? world.Set<SavedSovereigntyConflict>().Find(source.SystemId)
            : null;
}
