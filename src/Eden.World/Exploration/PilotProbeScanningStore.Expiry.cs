using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class PilotProbeScanningStore
{
    private const int ProbeDeadlinesPerTick = 256;

    void IProbeExpiryTicks.Advance()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }

        long now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var due = live.Economy.DueProbes(now, ProbeDeadlinesPerTick);
        foreach (var (pilotId, systemId) in due.Select(probe => (probe.PilotId, probe.SystemId)).Distinct())
        {
            SettleDue(pilotId, systemId, now);
        }
    }

    public void SettleDue(long pilotId, int systemId, long now)
    {
        if (LiveWorld.Find(database.Path) is not { } live || !live.Economy.MayHaveDueProbes(now))
        {
            return;
        }
        Write(
            pilotId,
            (world, catalog) =>
            {
                SettleDue(world, catalog, pilotId, systemId, now);
                return true;
            },
            (_, _) => new(pilots: [pilotId], systems: [systemId])
        );
    }

    internal static void SettleDue(WorldAction world, CatalogDbContext catalog, long pilotId, int systemId, long now)
    {
        if (world is EconomyTransaction resident)
        {
            SettleReturns(resident, catalog, pilotId, systemId, now);
            SettleExpired(resident, catalog, pilotId, systemId, now);
        }
    }

    private static void SettleReturns(EconomyTransaction world, CatalogDbContext catalog, long pilotId, int systemId, long now)
    {
        var due = world
            .Filter<SavedScanProbe>(probe =>
                probe.PilotId == pilotId && probe.SystemId == systemId && probe.ReturnAt <= now && probe.ReturnAt < probe.ExpiresAt
            )
            .OrderBy(probe => probe.ReturnAt)
            .ThenBy(probe => probe.Id)
            .ToArray();
        if (due.Length == 0)
        {
            return;
        }
        var pilot = world.Pilots.Find(pilotId);
        var recovered =
            pilot is { ActiveShip.Position: not null } && SystemId(pilot, catalog) == systemId
                ? RecoverFitting(
                    world,
                    catalog,
                    pilotId,
                    pilot.ActiveShipId,
                    due.Where(probe => Transit(probe)?.ReturnShipId == pilot.ActiveShipId).ToArray()
                )
                : [];
        foreach (var probe in due.Except(recovered))
        {
            probe.ReturnAt = null;
            probe.TransitJson = null;
        }
        world.RemoveRange(recovered);
    }

    private static void SettleExpired(EconomyTransaction world, CatalogDbContext catalog, long pilotId, int systemId, long now)
    {
        var expired = world
            .Filter<SavedScanProbe>(p => p.PilotId == pilotId && p.SystemId == systemId && p.ExpiresAt <= now)
            .OrderBy(p => p.ExpiresAt)
            .ThenBy(p => p.Id)
            .ToArray();
        if (expired.Length == 0)
        {
            return;
        }

        var present = world.SelectedHumanPilots.FirstOrDefault(p => p.PilotId == pilotId && p.SystemId == systemId);
        if (
            present is not null
            && world.Pilots.Find(pilotId) is { ActiveShip.Position: not null } pilot
            && SystemId(pilot, catalog) == systemId
            && catalog.RequireItem(pilot.ActiveShip.TypeId).GroupId != CapsuleGroup
        )
        {
            var eligible = expired
                .Where(probe => probe.ReturnAt is null && !probe.Inactive && probe.ExpiresAt > present.EnteredSystemAt)
                .ToArray();
            RecoverFitting(world, catalog, pilotId, pilot.ActiveShipId, eligible);
        }
        world.RemoveRange(expired);
    }
}
