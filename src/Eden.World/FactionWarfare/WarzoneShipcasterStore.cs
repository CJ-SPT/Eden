using System.Collections.Concurrent;
using System.Collections.Immutable;
using Eden.Data.World.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Docking;
using Eden.World.Exploration;
using Eden.World.Flight;
using Eden.World.Maps;
using Eden.World.Propulsion;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.FactionWarfare;

[Injectable(InjectionType.Singleton)]
internal sealed class WarzoneShipcasterStore(WorldDatabase database, SqliteWorld ships, TimeProvider clock) : IWarzoneShipcasters
{
    // Eden's initial empire network is seeded against the pinned build cycle.
    private static readonly long s_initialLink = new DateTime(2026, 10, 29, 0, 0, 0, DateTimeKind.Utc).ToFileTimeUtc();
    private readonly ConcurrentDictionary<int, ContactView> _contactViews = new();

    private LiveWorld Owner =>
        LiveWorld.Find(database.Path) ?? throw new InvalidDataException("Shipcaster travel requires the resident world.");

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public IReadOnlyList<MilitiaFaction> Factions()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WarzoneShipcasterCatalog.Read(catalog).Launchers.Values.Select(launcher => launcher.Faction).Order().ToArray();
    }

    public IReadOnlyList<ShipcasterLandingPad> LandingPads(MilitiaFaction? faction)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var network = WarzoneShipcasterCatalog.Read(catalog);
        return network.LandingPads.Count == 0
            ? []
            : Owner.Economy.Inspect(world =>
                network
                    .LandingPads.Values.Where(pad => faction is null || pad.Faction == faction)
                    .OrderBy(pad => pad.Faction)
                    .ThenBy(pad => pad.SystemId)
                    .Select(pad => ReadPad(world, pad))
                    .ToArray()
            );
    }

    public IReadOnlyList<StaticSpaceObject> Contacts(int systemId)
    {
        if (!FactionWarzoneCatalog.Systems.ContainsKey(systemId) && !FactionWarzoneCatalog.Headquarters.Any(h => h.SystemId == systemId))
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        var network = WarzoneShipcasterCatalog.Read(catalog);
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        long now = Now;
        long generation = catalog.Definitions.Identity.Generation;
        long revision = live.Economy.WarzoneRevision;
        bool cache =
            !live.HasPersistenceOwnership
            || (!live.Economy.HasActiveAction && !live.HasOpenSqlTransaction && !live.HasUnpublishedSqlChanges);
        if (
            cache
            && _contactViews.TryGetValue(systemId, out var previous)
            && previous.Catalog == generation
            && previous.Warzone == revision
            && now >= previous.From
            && now < previous.Until
        )
        {
            return previous.Objects;
        }
        IReadOnlyList<StaticSpaceObject> objects;
        long until;
        if (network.Launchers.TryGetValue(systemId, out var launcher))
        {
            var windows = live.Economy.Inspect(world => Windows(world, launcher, now));
            var active = WarzoneShipcasterRules.ActiveWindow(windows, now)?.Pad;
            var first = windows[0];
            until =
                first.Pad is null ? long.MaxValue
                : active is null ? first.StartsAt + 1
                : first.EndsAt;
            objects = [launcher.Body with { Shipcaster = new(windows, active, null) }];
        }
        else if (network.LandingPads.TryGetValue(systemId, out var pad))
        {
            bool disrupted = live.Economy.Inspect(world => ReadPad(world, pad).Disrupted);
            var state = disrupted ? ShipcasterPadState.Disrupted : ShipcasterPadState.Linked;
            until = long.MaxValue;
            objects = [pad.Body with { Shipcaster = new([], null, state) }];
        }
        else
        {
            return [];
        }
        if (cache)
        {
            _contactViews[systemId] = new(generation, revision, now, until, objects);
        }
        return objects;
    }

    public ShipcasterTransit Prepare(long pilotId, long shipId, ShipcasterJump jump)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return Owner.Economy.Inspect(
            world =>
            {
                long now = Now;
                var route = Validate(world, catalog, pilotId, shipId, jump, now);
                var window = WarzoneShipcasterRules.ActiveWindow(Windows(world, route.Launcher, now), now);
                if (window is not { Pad.Id: var activePad } || activePad != route.Pad.Body.Id)
                {
                    throw new InvalidDataException("The requested shipcaster link is closed or disrupted.");
                }
                return new ShipcasterTransit(jump, route.Pad.Body, SystemObjects.FindSystem(catalog, route.Pad.SystemId), window, now);
            },
            new(pilots: [pilotId], ships: [shipId])
        );
    }

    public DockedPilot Transfer(long pilotId, long shipId, ShipcasterTransit transit)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var live = Owner;
        var jump = transit.Jump;
        using var action = live.Economy.Begin(new(systems: [jump.DestinationSystemId], pilots: [pilotId], ships: [shipId]));
        long now = Now;
        var route = Validate(action, catalog, pilotId, shipId, jump, now);
        if (
            transit.RequestedAt > now
            || transit.Window.Pad?.Id != jump.LandingPadId
            || !WarzoneShipcasterRules.IsOpen(transit.Window, transit.RequestedAt)
            || ReadPad(action, route.Pad).Disrupted
        )
        {
            throw new InvalidDataException("The accepted shipcaster link is no longer available.");
        }
        var pad = route.Pad.Body;
        var arrival = GateTravelRules.Arrival(shipId, pad.Position, pad.Radius, route.ShipRadius);
        PilotProbeScanningStore.RecoverForTravel(action, catalog, pilotId, shipId, route.Launcher.SystemId, now);
        SqliteWorld.SetPosition(action, catalog, shipId, arrival, route.Pad.SystemId, now);
        GateCloakPersistence.Start(action, shipId, now);
        MapStatisticsStore.Record(action, route.Pad.SystemId, now, Eden.Gameplay.Maps.MapActivityKind.Jump);
        var pilot = ships.FindPilot(action, route.Pilot.AccountId, pilotId)!;
        action.Commit();
        live.Heat.ClearSelection(pilotId, shipId);
        return pilot;
    }

    private sealed record ValidatedRoute(Pilot Pilot, ShipcasterLauncher Launcher, ShipcasterPad Pad, double ShipRadius);

    private sealed record ContactView(long Catalog, long Warzone, long From, long Until, IReadOnlyList<StaticSpaceObject> Objects);

    private static ValidatedRoute Validate(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long shipId,
        ShipcasterJump jump,
        long now
    )
    {
        if (
            world.Pilots.Find(pilotId) is not { } pilot
            || pilot.ActiveShipId != shipId
            || pilot.ActiveShip.OwnerId != pilotId
            || pilot.ActiveShip.StoredInId is not null
            || pilot.ActiveShip.Position is not { } position
        )
        {
            throw new InvalidDataException("Use an empire shipcaster from your active ship in space.");
        }
        int origin = CrimewatchPersistence.System(catalog, pilot.ActiveShip);
        var network = WarzoneShipcasterCatalog.Read(catalog);
        if (
            !network.Launchers.TryGetValue(origin, out var launcher)
            || launcher.Body.Id != jump.LauncherId
            || launcher.LandingPads.FirstOrDefault(pad => pad.SystemId == jump.DestinationSystemId && pad.Body.Id == jump.LandingPadId)
                is not { } destination
        )
        {
            throw new InvalidDataException("The requested shipcaster destination is unavailable.");
        }
        if (MilitiaEnlistmentStore.Effective(world, pilot) != launcher.Faction)
        {
            throw new InvalidDataException("Enlist with the shipcaster's corresponding empire militia before using it.");
        }
        var hull = catalog.RequireItem(pilot.ActiveShip.TypeId);
        double radius = hull.Radius ?? 0;
        if (
            new SpacePosition(position.X, position.Y, position.Z).DistanceTo(launcher.Body.Position)
            > launcher.Body.Radius + radius + WarzoneShipcasterRules.ActivationRange
        )
        {
            throw new InvalidDataException("Approach within 5,000 m of the shipcaster before jumping.");
        }
        EntosisPersistence.RequireTravel(world, shipId, now);
        PilotCapitalTravelStore.RequireMobile(world, catalog, pilotId, shipId, now);
        LanceDisruption.RequireTravel(world, shipId, now);
        CrimewatchPersistence.CheckTravel(world, catalog, pilot, CrimewatchTravel.Jump, now, destination.SystemId);
        return new(pilot, launcher, destination, radius);
    }

    private static ImmutableArray<ShipcasterWindow> Windows(WorldAction world, ShipcasterLauncher launcher, long now) =>
        WarzoneShipcasterRules.Windows(launcher.LandingPads.Select(pad => ReadPad(world, pad)).Where(pad => !pad.Disrupted).ToArray(), now);

    private static ShipcasterLandingPad ReadPad(WorldAction world, ShipcasterPad pad) =>
        new(pad.Body.Id, pad.SystemId, pad.Faction, s_initialLink, FactionWarzoneStore.Occupier(world, pad.SystemId) != pad.Faction);
}
