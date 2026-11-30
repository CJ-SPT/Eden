using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;

namespace Eden.World.Capsuleers;

internal sealed record NullsecDestination(int[] Systems, NullsecExpeditionWork Work);

internal static partial class CapsuleerTrafficRoutes
{
    private const ulong QuietRoamingDestinationPenalty = 4;
    private const ulong LightTrafficPenalty = 2;
    private const ulong BusyRoamingPopulation = 5;

    internal static bool IsNullsec(CatalogProvider catalog, int system) => catalog.SystemContentSecurity(system) is <= 0;

    internal static bool IsRoamingSpace(CatalogProvider catalog, int system) =>
        PatrolRules.IsRoamingSpace(catalog.SystemContentSecurity(system));

    internal static NullsecDestination? NullsecExpedition(
        CatalogDbContext catalog,
        int source,
        HullClass hull,
        CapsuleerPopulationPolicy policy,
        IReadOnlySet<int> avoided,
        bool ratting,
        bool roaming,
        ulong draw,
        Func<int, int>? population = null
    )
    {
        var definitions = catalog.Definitions;
        var nearby = Nearby(catalog, source, hull, NullsecExpeditionRules.MaximumJumps, avoided);
        var work = roaming ? NullsecExpeditionWork.Roaming : NullsecExpeditionWork.Ratting;
        (bool Nullsec, bool MultipleNullSystems, bool MultipleJumps, ulong Rank) best = default;
        int[]? selected = null;
        foreach (var (system, jumps) in nearby.Systems)
        {
            bool nullsec = IsNullsec(definitions, system);
            if (
                jumps < NullsecExpeditionRules.MinimumJumps
                || !nullsec && (!roaming || best.Nullsec || !IsRoamingSpace(definitions, system))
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
            ulong residents = (ulong)(population?.Invoke(system) ?? 0);
            // Bounded public activity bias keeps a hub from dominating every departure.
            ulong divisor = roaming
                ? residents == 0
                    ? QuietRoamingDestinationPenalty
                    : residents < BusyRoamingPopulation
                        ? LightTrafficPenalty
                        : 1UL
                : 1UL + residents;
            ulong rank = destinationDraw / divisor;
            bool multipleJumps = jumps > NullsecExpeditionRules.MinimumJumps;
            // Only reconstruct paths whose best possible priority could beat the current destination.
            if (
                selected is not null && (nullsec, nullsec && multipleJumps, multipleJumps, rank).CompareTo(best) <= 0
                || nearby.PathTo(system, destinationDraw) is not { } systems
            )
            {
                continue;
            }
            var priority = (nullsec, nullsec && systems.Skip(1).Count(next => IsNullsec(definitions, next)) >= 2, multipleJumps, rank);
            if (selected is null || priority.CompareTo(best) > 0)
            {
                best = priority;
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
