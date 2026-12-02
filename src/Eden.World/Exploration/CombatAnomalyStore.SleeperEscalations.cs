using System.Text.Json;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Docking;
using Eden.Data.World.Exploration;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Exploration;

internal sealed partial class CombatAnomalyStore
{
    private const int AvengerSlot = 950;
    private const int RelaySlot = 960;
    private const int DrifterSlot = 961;
    private const long FirstDrifterWarpDelay = TimeSpan.TicksPerMinute;
    private const long DrifterWarpInterval = 5 * TimeSpan.TicksPerMinute;
    private const double DrifterGridOffset = 70_000;
    private const double DefaultDrifterWarpSpeed = 3;
    private static readonly JsonSerializerOptions s_transitJson = new() { IgnoreReadOnlyProperties = true };

    internal static void AdvanceSleeperEscalations(WorldDatabase database, int system, long now, IPilotCombatPresence? presence = null)
    {
        var live = LiveWorld.Find(database.Path);
        if (!WormholeRules.IsWormholeSystem(system) || live is null)
        {
            return;
        }
        long nextTick = now - now % TimeSpan.TicksPerSecond + TimeSpan.TicksPerSecond;
        if (presence is null && live.SleeperEscalationViews.TryGetValue(system, out var view) && now >= view.From && now < view.Until)
        {
            return;
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (catalog.Read(CatalogData.Client.Systems, (long)system)?.WormholeClassID is not (5 or 6))
        {
            live.SleeperEscalationViews[system] = (now, nextTick);
            return;
        }
        using var action = live.Economy.Begin(new(systems: [system]));
        var active = action
            .Filter<SavedSleeperSite>(s =>
                s.SystemId == system && (s.ExpiresAt > now || s.DrifterWarpAt < nextTick || s.DrifterTransitJson != null)
            )
            .ToArray();
        long until = nextTick;
        foreach (var state in active)
        {
            var site = action.Set<WorldCombatAnomaly>().Find(state.Id)!;
            var definition = SiteDefinition(catalog, site);
            if (state.ExpiresAt > now && site.Wave >= 0 && site.CompletedAt is null)
            {
                UpdateSleeperCapital(action, catalog, site, definition, now, presence ?? live.CombatPresence);
            }
            if (state.DrifterWarpAt <= now || state.DrifterTransitJson is not null)
            {
                until = Math.Min(until, AdvanceDrifter(action, catalog, site, state, now));
            }
            else if (state.DrifterWarpAt is long warp)
            {
                until = Math.Min(until, warp);
            }
        }
        action.AfterCommit(() => live.SleeperEscalationViews[system] = (now, until));
        action.Commit();
    }

    private static bool IsOrdinaryMember(CombatAnomalyDefinition definition, WorldNpc npc) =>
        definition.WormholeClass < 5
        || npc.TypeId != SleeperEscalationRules.Avenger
            && npc.TypeId != SleeperEscalationRules.Relay
            && !SleeperEscalationRules.IsDrifter(npc.TypeId);

    private static bool IsSleeperEscalationObject(StaticSpaceObject body) =>
        body.TypeId is SleeperEscalationRules.Beacon or SleeperEscalationRules.Relay;

    internal static StaticSpaceObject? SleeperBeacon(WorldAction world, WorldCombatAnomaly site, CombatAnomalyDefinition definition) =>
        definition.WormholeClass >= 5
        && world.Set<SavedSleeperSite>().Find(site.Id)?.CapitalState == SleeperCapitalState.Active
        && definition.Objects.FirstOrDefault(body => body.TypeId == SleeperEscalationRules.Beacon) is { } beacon
            ? beacon with
            {
                Id = checked(
                    CombatAnomalyRules.FirstObjectId
                    + (site.Id - CombatAnomalyRules.FirstSiteId) * AnomalyEncounterRules.ObjectsPerSite
                    + AnomalyEncounterRules.ObjectsPerSite
                    - 1
                ),
                Position = new SpacePosition(site.X, site.Y, site.Z) + beacon.Position,
                IsGlobal = false,
                Solid = false,
            }
            : null;

    private static void UpdateSleeperCapital(
        WorldAction world,
        CatalogDbContext catalog,
        WorldCombatAnomaly site,
        CombatAnomalyDefinition definition,
        long now,
        IPilotCombatPresence? presence = null,
        bool secondWaveStarting = false
    )
    {
        if (
            definition.WormholeClass < 5
            || !definition.Objects.Any(body => body.TypeId == SleeperEscalationRules.Beacon)
            || site.CompletedAt is not null
            || site.Wave < 0
        )
        {
            return;
        }
        var state = SleeperState(world, site);
        if (state.ExpiresAt <= now || state.CapitalState == SleeperCapitalState.Closed)
        {
            return;
        }
        bool combat = definition.WormholeKind == WormholeSiteKind.Combat;
        bool beforeSecondWave = combat && site.Wave < SleeperEscalationRules.SecondWave;
        if (state.CapitalState == SleeperCapitalState.None && combat && !beforeSecondWave)
        {
            return;
        }
        SpacePosition origin = new(site.X, site.Y, site.Z);
        bool capital = HasSleeperCapital(world, catalog, site.SystemId, origin, presence);
        if (state.CapitalState == SleeperCapitalState.None && capital)
        {
            state.CapitalState = SleeperCapitalState.Active;
            for (int index = 0; index < SleeperEscalationRules.AvengerCount(definition.WormholeClass); index++)
            {
                var point = origin + definition.Spawner + new SpacePosition((index + 1) * NpcSpawnRules.MemberSpacing, 0, 0);
                SpawnSleeperSpecial(world, catalog, site, SleeperEscalationRules.Avenger, AvengerSlot + index, point, now);
            }
            Invalidate(world, site.SystemId);
        }
        else if (state.CapitalState == SleeperCapitalState.Active && (!beforeSecondWave || secondWaveStarting) && !capital)
        {
            state.CapitalState = SleeperCapitalState.Closed;
            RetireSleeperAvengers(world, site, now);
            Invalidate(world, site.SystemId);
        }
    }

    private static bool HasSleeperCapital(
        WorldAction world,
        CatalogDbContext catalog,
        int system,
        SpacePosition origin,
        IPilotCombatPresence? presence
    )
    {
        presence ??= LiveWorld.Find(world.WorldPath)?.CombatPresence;
        if (presence is not null)
        {
            return presence
                .NearbyShips(system, origin)
                .Any(id =>
                    IsCapital(id)
                    && presence.FindArea(system, id) is { } ship
                    && !presence.IsTravelProtected(system, id)
                    && origin.DistanceTo(ship.Position) <= SleeperEscalationRules.CapitalRange
                );
        }
        return world
            .Filter<FlightPosition>(position => position.SystemId == system)
            .AsEnumerable()
            .Any(position =>
                origin.DistanceTo(new(position.X, position.Y, position.Z)) <= SleeperEscalationRules.CapitalRange
                && IsCapital(position.ShipId)
            );

        bool IsCapital(long id) =>
            world.Ships.Find(id) is { } ship
            && world.Pilots.Find(ship.OwnerId)?.ActiveShipId == id
            && world.Set<ShipLoss>().Find(id) is null
            && catalog.FittingType(ship.TypeId) is { } hull
            && SleeperEscalationRules.IsEligibleCapital(
                hull.GroupId,
                catalog.FittingAttributes(hull.Id).GetValueOrDefault(DogmaAttributeId.IsCapitalSize) > 0
            );
    }

    private static bool FinishSleeperBase(
        WorldAction world,
        CatalogDbContext catalog,
        WorldCombatAnomaly site,
        CombatAnomalyDefinition definition,
        long now
    )
    {
        if (definition.WormholeClass < 5 || !definition.Objects.Any(IsSleeperEscalationObject))
        {
            return false;
        }
        if (definition.WormholeKind is WormholeSiteKind.Data or WormholeSiteKind.Relic)
        {
            // The exploration parent owns the lifetime of the hacking grid.
            return true;
        }
        if (definition.SleeperRelayPosition is not { } relay)
        {
            return false;
        }
        var state = SleeperState(world, site);
        if (state.RelayId is null)
        {
            var point = new SpacePosition(site.X, site.Y, site.Z) + relay;
            state.RelayId = SpawnSleeperSpecial(world, catalog, site, SleeperEscalationRules.Relay, RelaySlot, point, now);
        }
        if (state.DrifterId is long id && world.Set<WorldNpc>().Find(id) is { DestroyedAt: not null })
        {
            RetireSleeper(world, site, now);
        }
        return true;
    }

    private static void AttackSleeperRelay(WorldAction world, CatalogDbContext catalog, WorldNpc relay, long now)
    {
        if (
            world.Set<WorldCombatAnomaly>().Find(relay.EncounterId) is not { CompletedAt: null } site
            || world.Set<SavedSleeperSite>().Find(site.Id) is not { DrifterId: null } state
            || state.RelayId != relay.Id
            || state.ExpiresAt <= now
        )
        {
            return;
        }
        var definition = SiteDefinition(catalog, site);
        UpdateSleeperCapital(world, catalog, site, definition, now);
        int type = state.CapitalState == SleeperCapitalState.Active ? SleeperEscalationRules.Response : SleeperEscalationRules.Recon;
        SpacePosition point = new(relay.X + DrifterGridOffset, relay.Y, relay.Z);
        state.DrifterId = SpawnSleeperSpecial(world, catalog, site, type, DrifterSlot, point, now);
        state.DrifterWarpAt = checked(now + FirstDrifterWarpDelay);
        Invalidate(world, site.SystemId);
    }

    private static long SpawnSleeperSpecial(
        WorldAction world,
        CatalogDbContext catalog,
        WorldCombatAnomaly site,
        int type,
        int slot,
        SpacePosition point,
        long now
    )
    {
        var profile = new NpcProfileCatalog().Read(catalog, type);
        long id = world.AvailableNpcId(
            checked(CombatAnomalyRules.FirstNpcId + (site.Id - CombatAnomalyRules.FirstSiteId) * AnomalyEncounterRules.NpcsPerSite + slot)
        );
        world.Add(
            new WorldNpc
            {
                Id = id,
                SystemId = site.SystemId,
                TypeId = type,
                Role = type == SleeperEscalationRules.Relay ? NpcRole.MissionStructure : NpcRole.Pirate,
                AnchorKind = NpcAnchorKind.Anomaly,
                EncounterId = site.Id,
                SpawnSlot = slot,
                AcquisitionRange = NpcEncounterDefinitions.VisibilityRange,
                CorporationId = SleeperRules.SystemOwner,
                FactionId = SleeperRules.FactionId,
                HomeX = point.X,
                HomeY = point.Y,
                HomeZ = point.Z,
                X = point.X,
                Y = point.Y,
                Z = point.Z,
                ShieldCharge = profile.Defense.Shield,
                UpdatedAt = now,
                MotionAt = now,
                ExpiresAt = SleeperEscalationRules.IsDrifter(type) ? null : SleeperState(world, site).ExpiresAt,
            }
        );
        return id;
    }

    private static void RetireSleeperAvengers(WorldAction world, WorldCombatAnomaly site, long now)
    {
        foreach (
            var npc in world.Filter<WorldNpc>(n =>
                n.EncounterId == site.Id && n.TypeId == SleeperEscalationRules.Avenger && n.DestroyedAt == null && n.RetiredAt == null
            )
        )
        {
            npc.RetiredAt = now;
        }
    }

    private static long AdvanceDrifter(
        WorldAction world,
        CatalogDbContext catalog,
        WorldCombatAnomaly site,
        SavedSleeperSite state,
        long now
    )
    {
        if (state.DrifterId is not long id || world.Set<WorldNpc>().Find(id) is not { DestroyedAt: null, RetiredAt: null } npc)
        {
            state.DrifterWarpAt = null;
            state.DrifterTransitJson = null;
            return long.MaxValue;
        }
        if (state.DrifterTransitJson is not null)
        {
            SettleDrifterTransit(catalog, npc, state, now);
            return state.DrifterWarpAt!.Value;
        }
        var tackle = world
            .Filter<WorldTackle>(t => t.TargetId == id && t.TargetKind == TackleTargetKind.Npc && t.ExpiresAt > now)
            .AsEnumerable()
            .Where(t => !TackleDefinitions.Web(t.Effect))
            .ToArray();
        double stability = -catalog.FittingAttributes(npc.TypeId).GetValueOrDefault(DogmaAttributeId.WarpScrambleStatus);
        if (tackle.Sum(t => t.Strength) > Math.Max(0, stability))
        {
            return tackle.Min(t => t.ExpiresAt);
        }
        SpacePosition home = NpcMotion.Home(npc, catalog);
        var destinations = catalog
            .CelestialsInSystem(site.SystemId)
            .Where(c => c.GroupId is 6 or 7 or 8 && home.DistanceTo(new(c.X, c.Y, c.Z)) > NpcEncounterDefinitions.VisibilityRange)
            .OrderBy(c => c.Id)
            .ToArray();
        if (destinations.Length == 0)
        {
            state.DrifterWarpAt = checked(now + DrifterWarpInterval);
            return state.DrifterWarpAt.Value;
        }
        var target = destinations[(int)(NpcSpawnRules.Seed(site.SystemId, id, (int)(now / DrifterWarpInterval)) % destinations.Length)];
        SpacePosition origin = NpcMotion.Position(npc);
        SpacePosition destination = new(target.X + DrifterGridOffset + target.Radius.GetValueOrDefault(), target.Y, target.Z);
        var flight = DrifterFlight(catalog, npc.TypeId);
        var course = new WarpCourse(origin, destination, 0, flight, 0);
        long arrives = checked(now + (long)Math.Ceiling(course.DurationSeconds(DrifterExitSpeed(flight))) * TimeSpan.TicksPerSecond);
        state.DrifterWarpAt = arrives;
        state.DrifterTransitJson = JsonSerializer.Serialize(
            new NpcWarpTransit(origin, destination, now, arrives, flight.WarpSpeed),
            s_transitJson
        );
        (npc.HomeX, npc.HomeY, npc.HomeZ) = (destination.X, destination.Y, destination.Z);
        npc.Navigation = NpcNavigationState.Warping;
        npc.MotionAt = now;
        if (world.Set<NpcAggression>().Find(id) is { } aggression)
        {
            world.Remove(aggression);
        }
        if (site.CompletedAt is null)
        {
            RetireSleeper(world, site, now);
        }
        return arrives;
    }

    internal static NpcWarpTransit? DrifterTransit(WorldAction world, WorldNpc npc) =>
        npc.Navigation == NpcNavigationState.Warping
        && npc.AnchorKind == NpcAnchorKind.Anomaly
        && SleeperEscalationRules.IsDrifter(npc.TypeId)
        && world.Set<SavedSleeperSite>().Find(npc.EncounterId)?.DrifterTransitJson is { } json
            ? JsonSerializer.Deserialize<NpcWarpTransit>(json, s_transitJson)
            : null;

    private static void SettleDrifterTransit(CatalogDbContext catalog, WorldNpc npc, SavedSleeperSite state, long now)
    {
        var transit = JsonSerializer.Deserialize<NpcWarpTransit>(state.DrifterTransitJson!, s_transitJson)!;
        if (now < transit.ArrivesAt)
        {
            var flight = DrifterFlight(catalog, npc.TypeId);
            var sample = transit.Course(0, now, flight).Sample(0, DrifterExitSpeed(flight));
            (npc.X, npc.Y, npc.Z) = (sample.Position.X, sample.Position.Y, sample.Position.Z);
            (npc.VelocityX, npc.VelocityY, npc.VelocityZ) = (sample.Velocity.X, sample.Velocity.Y, sample.Velocity.Z);
        }
        else
        {
            (npc.X, npc.Y, npc.Z) = (transit.Destination.X, transit.Destination.Y, transit.Destination.Z);
            npc.VelocityX = npc.VelocityY = npc.VelocityZ = 0;
            npc.Navigation = NpcNavigationState.Idle;
            state.DrifterTransitJson = null;
            state.DrifterWarpAt = checked(transit.ArrivesAt + DrifterWarpInterval);
        }
        npc.MotionAt = now;
    }

    private static FlightProperties DrifterFlight(CatalogDbContext catalog, int typeId)
    {
        var profile = new NpcProfileCatalog().Read(catalog, typeId);
        return new(
            0,
            (float)(profile.Type.Radius ?? 0),
            profile.Type.Mass ?? 0,
            NpcMotionRules.Agility(profile.Attributes),
            (float)profile.Attributes[DogmaAttributeId.MaxVelocity],
            profile.Attributes.GetValueOrDefault(DogmaAttributeId.WarpSpeedMultiplier, DefaultDrifterWarpSpeed)
        );
    }

    private static double DrifterExitSpeed(FlightProperties flight) => Math.Min(flight.MaxSpeed / 2, 100);
}
