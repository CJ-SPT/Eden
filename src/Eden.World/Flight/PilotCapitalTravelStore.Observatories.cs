using Eden.Data.Catalog;
using Eden.Data.World.Fittings;
using Eden.Data.World.Flight;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Propulsion;
using Eden.World.Runtime;

namespace Eden.World.Flight;

internal sealed partial class PilotCapitalTravelStore
{
    public void Advance(long now) => AdvanceObservatories(now, Random.Shared.NextDouble);

    internal void AdvanceObservatories(long now, Func<double> roll)
    {
        if (LiveWorld.Find(database.Path) is not { Economy: var economy } || !economy.MayHaveObservatories(now))
        {
            return;
        }
        var systems = economy.Inspect(world =>
            world
                .Filter<SavedCynoDeployable>(row => row.TypeId == MobileObservatoryRules.TypeId)
                .Where(row => row.NextDecloakPingAt > 0 && row.NextDecloakPingAt <= now && row.ExpiresAt > now)
                .Select(row => row.SystemId)
                .Distinct()
                .ToArray()
        );
        if (systems.Length == 0)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var profile = catalog.Definition(s_mobileProfiles, MobileObservatoryRules.TypeId);
        foreach (int system in systems)
        {
            using var world = economy.Begin(new(systems: [system]));
            var due = MobileRows(world, system, now)
                .Where(row => row.TypeId == MobileObservatoryRules.TypeId && row.NextDecloakPingAt > 0 && row.NextDecloakPingAt <= now)
                .OrderBy(row => row.NextDecloakPingAt)
                .ThenBy(row => row.Id)
                .ToArray();
            if (due.Length == 0)
            {
                continue;
            }
            var targets = world
                .Filter<SpatialNavigationState>(state => state.CloakModuleId != 0)
                .AsEnumerable()
                .Where(state =>
                    world.Ships.Find(state.ShipId) is { Position: { } position } ship
                    && (position.SystemId ?? catalog.FindStation(ship.StationId)?.SolarSystemId) == system
                )
                .OrderBy(state => state.ShipId)
                .ToArray();
            foreach (var observatory in due)
            {
                long ping = observatory.NextDecloakPingAt;
                do
                {
                    foreach (var target in targets)
                    {
                        if (
                            target.CloakModuleId == 0
                            || target.CloakStartedAt > ping
                            || target.CloakStabilizedUntil > ping
                            || world.Set<ActiveFittedModule>().Find(target.CloakModuleId) is not { } active
                            || active.ShipId != target.ShipId
                            || roll() >= profile.DecloakProbability
                        )
                        {
                            continue;
                        }
                        PilotSpatialModuleStore.EndCloak(world, target, now);
                        world.Remove(active);
                    }
                    ping = checked(ping + profile.DecloakInterval);
                } while (ping <= now && ping < observatory.ExpiresAt);
                observatory.NextDecloakPingAt = ping < observatory.ExpiresAt ? ping : 0;
            }
            world.Commit();
        }
    }
}
