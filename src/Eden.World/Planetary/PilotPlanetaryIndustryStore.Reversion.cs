using Eden.Data.World.Corporations;
using Eden.Data.World.Planetary;
using Eden.Gameplay.Planetary;
using Eden.World.Runtime;

namespace Eden.World.Planetary;

internal sealed partial class PilotPlanetaryIndustryStore
{
    public void RevertClosedCorporationOffices(IReadOnlyList<PlanetaryOrbitalLocation> locations)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            throw new InvalidDataException("Orbital reversion requires a resident world.");
        }
        var systems = locations.Select(location => location.SystemId).Distinct().ToArray();
        if (systems.Any(system => !database.Catalog.Systems.ContainsKey(system)))
        {
            throw new InvalidDataException("Choose existing solar systems for orbital reversion.");
        }
        using var world = live.Economy.Begin(new(systems: systems));
        long now = Now;
        List<SavedPlanetaryOffice> stranded = [];
        foreach (var location in locations)
        {
            var office = RequireOffice(world, location.OfficeId);
            if (office.SystemId != location.SystemId || !PlanetaryOrbitStore.OfficeOnline(office, now))
            {
                throw new InvalidDataException("Choose online customs offices in their recorded solar systems.");
            }
            if (office.CorporationId == 0)
            {
                continue;
            }
            if (
                world.Set<SavedCorporation>().Find(office.CorporationId) is not { ClosedAt: long closedAt }
                || closedAt > now
                || office.OwnershipStartedAt > closedAt
            )
            {
                throw new InvalidDataException("Only customs offices stranded by a closed corporation can revert to InterBus.");
            }
            stranded.Add(office);
        }
        foreach (var office in stranded)
        {
            // The existing NPC tariff path uses owner 0 and publishes the canonical InterBus corporation on the wire.
            office.CorporationId = 0;
            office.OwnershipStartedAt = now;
            office.PolicyJson = "";
            office.ReinforceHour = 0;
        }
        if (stranded.Count > 0)
        {
            world.Commit();
        }
    }
}
