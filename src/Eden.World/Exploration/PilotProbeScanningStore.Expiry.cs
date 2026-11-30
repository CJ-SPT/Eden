using Eden.Data.World.Exploration;
using Eden.Gameplay.Exploration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Exploration;

internal sealed partial class PilotProbeScanningStore
{
    private const int ProbeExpiriesPerTick = 256;

    void IProbeExpiryTicks.Advance()
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }

        long now = (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var due = live.Economy.DueProbeExpiries(now, ProbeExpiriesPerTick);
        foreach (var (pilotId, systemId) in due.Select(probe => (probe.PilotId, probe.SystemId)).Distinct())
        {
            SettleDue(pilotId, systemId, now);
        }
    }

    public void SettleDue(long pilotId, int systemId, long now)
    {
        if (LiveWorld.Find(database.Path) is not { } live || !live.Economy.MayHaveDueProbeExpiries(now))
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
            SettleExpired(resident, catalog, pilotId, systemId, now);
        }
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
            var eligible = expired.Where(probe => !probe.Inactive && probe.ExpiresAt > present.EnteredSystemAt).ToArray();
            RecoverFitting(world, catalog, pilotId, pilot.ActiveShipId, eligible);
        }
        world.RemoveRange(expired);
    }
}
