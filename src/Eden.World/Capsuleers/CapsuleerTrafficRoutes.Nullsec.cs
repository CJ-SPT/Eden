using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;

namespace Eden.World.Capsuleers;

internal sealed record NullsecDestination(int[] Systems, NullsecExpeditionWork Work);

internal readonly record struct HuntActivity(int InSpace, int Assigned, int FriendlyAssigned, int ReportedDemand)
{
    internal int Priority => ReportedDemand > FriendlyAssigned ? ReportedDemand - FriendlyAssigned : -Assigned;
}

internal static partial class CapsuleerTrafficRoutes
{
    private const ulong QuietHuntDrawSalt = 0x9E3779B97F4A7C15UL;
    private const ulong TrafficHuntDrawSalt = 0xD1B54A32D192ED03UL;

    internal static bool IsNullsec(CatalogProvider catalog, int system) => catalog.SystemContentSecurity(system) is <= 0;

    internal static bool IsRoamingSpace(CatalogProvider catalog, int system) =>
        catalog.CanEnter(system) && PatrolRules.IsRoamingSpace(catalog.SystemContentSecurity(system));

    internal static NullsecDestination? NullsecExpedition(
        CatalogDbContext catalog,
        int source,
        HullClass hull,
        CapsuleerPopulationPolicy policy,
        IReadOnlySet<int> avoided,
        bool ratting,
        bool roaming,
        ulong draw,
        Func<int, int>? population = null,
        Func<int, HuntActivity>? huntActivity = null,
        int? maximumJumps = null
    )
    {
        var definitions = catalog.Definitions;
        var nearby = Nearby(catalog, source, hull, maximumJumps ?? policy.Patrol.ExpeditionMaximumJumps, avoided);
        var work = roaming ? NullsecExpeditionWork.Roaming : NullsecExpeditionWork.Ratting;
        (int Priority, bool Nullsec, bool MultipleNullSystems, bool MultipleJumps, ulong Rank) best = default;
        int[]? selected = null;
        foreach (var (system, jumps) in nearby.Systems)
        {
            bool nullsec = IsNullsec(definitions, system);
            if (
                jumps < NullsecExpeditionRules.MinimumJumps
                || !nullsec && (!roaming || !IsRoamingSpace(definitions, system))
                || !policy.CanWork(definitions, system)
            )
            {
                continue;
            }

            if (!roaming && (!ratting || definitions.BeltAnchors(system).Length == 0))
            {
                continue;
            }
            ulong destinationDraw = TravelerRoutineRules.Mix(draw ^ (uint)system);
            var activity = roaming ? huntActivity?.Invoke(system) ?? default : default;
            // Two independent tickets for any hunt system and just one extra for public traffic.
            // A higher population can never amplify that bonus. Committed hunts consume coverage immediately.
            ulong rank = roaming
                ? Math.Max(destinationDraw, TravelerRoutineRules.Mix(destinationDraw ^ QuietHuntDrawSalt))
                : destinationDraw / (1UL + (ulong)(population?.Invoke(system) ?? 0));
            if (roaming && activity.InSpace > activity.Assigned)
            {
                rank = Math.Max(rank, TravelerRoutineRules.Mix(destinationDraw ^ TrafficHuntDrawSalt));
            }
            int priority = roaming ? activity.Priority : 0;
            bool multipleJumps = jumps > NullsecExpeditionRules.MinimumJumps;
            // Only reconstruct paths whose best possible priority could beat the current destination.
            if (
                selected is not null && (priority, nullsec, nullsec && multipleJumps, multipleJumps, rank).CompareTo(best) <= 0
                || nearby.PathTo(system, destinationDraw) is not { } systems
            )
            {
                continue;
            }
            var candidate = (
                priority,
                nullsec,
                nullsec && systems.Skip(1).Count(next => IsNullsec(definitions, next)) >= 2,
                multipleJumps,
                rank
            );
            if (selected is null || candidate.CompareTo(best) > 0)
            {
                best = candidate;
                selected = systems;
            }
        }
        return selected is null ? null : new(selected, work);
    }

    internal static CapsuleerTrafficRoute? NullsecRefuge(
        CatalogDbContext catalog,
        int source,
        HullClass hull,
        CapsuleerPopulationPolicy policy,
        Predicate<int> canDockInSystem,
        IReadOnlySet<int> avoided,
        ulong draw
    )
    {
        var definitions = catalog.Definitions;
        var graph = definitions.GlobalDefinition(s_graph);
        var nearby = Nearby(catalog, source, hull, TrafficJourneyRules.MaximumJumps, avoided);
        foreach (
            var (system, _) in nearby
                .Systems.Where(stop =>
                    policy.CanWork(definitions, stop.SystemId)
                    && graph.Stations.ContainsKey(stop.SystemId)
                    && canDockInSystem(stop.SystemId)
                )
                .OrderBy(stop => stop.Jumps)
                .ThenBy(stop => TravelerRoutineRules.Mix(draw ^ (uint)stop.SystemId))
        )
        {
            if (nearby.PathTo(system, draw) is { } systems)
            {
                int station = graph.Stations[system].MaxBy(station => TravelerRoutineRules.Mix(draw ^ (uint)station));
                return new(station, station, systems.Reverse().ToArray());
            }
        }
        return null;
    }
}
