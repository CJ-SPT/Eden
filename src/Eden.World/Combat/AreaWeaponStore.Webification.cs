using Eden.Data.World.Characters;
using Eden.Data.World.Inventory;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.World.Catalog;
using Eden.World.Propulsion;
using Eden.World.Runtime.Economy;

namespace Eden.World.Combat;

internal sealed partial class AreaWeaponStore
{
    private static IQueryable<SavedInterdictionField> DueWebificationProbes(WorldAction world, int system, long now) =>
        world.Filter<SavedInterdictionField>(row =>
            row.SystemId == system && row.Kind == InterdictionKind.WebificationProbe && (row.ExpiresAt <= now || row.HitPoints <= 0)
        );

    private void SettleWebificationProbes(WorldAction world, CatalogDbContext catalog, int system, long now)
    {
        var due = DueWebificationProbes(world, system, now).OrderBy(row => row.ExpiresAt).ThenBy(row => row.Id).ToArray();
        if (due.Length == 0)
        {
            return;
        }
        var profile = InterdictionCatalog.Webification(catalog);
        var candidates = world
            .Positions.Where(row => row.SystemId == system)
            .AsEnumerable()
            .Concat(world.Positions.Where(row => row.SystemId == null))
            .Select(position => world.Ships.Find(position.ShipId))
            .OfType<Ship>()
            .Select(ship => world.Pilots.Find(ship.OwnerId) is { } pilot && pilot.ActiveShipId == ship.Id ? pilot : null)
            .OfType<Pilot>()
            .ToArray();
        foreach (var probe in due)
        {
            world.Remove(probe);
            if (probe.HitPoints <= 0 || profile is null)
            {
                continue;
            }
            long expires = InterdictionRules.Deadline(probe.ExpiresAt, profile.Duration);
            if (expires <= now)
            {
                continue;
            }
            SpacePosition center = new(probe.X, probe.Y, probe.Z);
            var source = world.Set<Pilot>().Find(probe.PilotId);
            foreach (
                var target in Targets(
                    world,
                    catalog,
                    system,
                    now,
                    (point, _) => point.DistanceTo(center) <= probe.Radius,
                    includeDrones: false,
                    pilotCandidates: candidates
                )
            )
            {
                if (source is not null)
                {
                    Aggression(world, catalog, source, probe.SourceShipId, probe.TypeId, target, system, now, expires);
                }
                var web = world.Set<SavedWebification>().Find(target.Id);
                if (web is not null && web.ExpiresAt >= expires)
                {
                    continue;
                }
                bool refresh = web?.ExpiresAt > probe.ExpiresAt;
                web ??= world.Add(new SavedWebification { TargetId = target.Id }).Entity;
                if (!refresh)
                {
                    web.ProbeId = probe.Id;
                    web.PilotId = probe.PilotId;
                    web.SourceShipId = probe.SourceShipId;
                }
                web.TargetKind = Identity(target).Kind;
                web.SystemId = system;
                web.SpeedFactor = profile.SpeedFactor;
                web.Radius = probe.Radius;
                web.StartedAt = probe.ExpiresAt;
                web.ExpiresAt = expires;
            }
        }
    }
}
