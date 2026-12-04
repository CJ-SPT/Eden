using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Protocol.Combat;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Targeting;
using ZLinq;

namespace Eden.Protocol.Flight;

internal readonly record struct FlightSceneContext(
    DockedPilot Pilot,
    bool InBallpark,
    bool CanTarget,
    int SimulatedStamp,
    StaticSpaceObject? Observer = null,
    long ShieldHarmonic = -1,
    long? SkyhookRaidLinkUntil = null
)
{
    internal SpacePosition? Position => Observer?.Position ?? Pilot.Position;
    internal long EntityId => Observer?.Id ?? Pilot.ShipId;
}

internal sealed class FlightScene(
    SharedSpace space,
    TimeProvider clock,
    IReadOnlyList<StaticSpaceObject> objects,
    FlightEffects effects,
    Action<DestinyCommand> update,
    Action<StampedDestinyUpdate> send,
    IPilotHealth? health,
    INpcEncounters? encounters,
    IWrecks? wrecks,
    IPilotMissiles? missiles,
    IPilotDrones? drones,
    IPilotCommandBursts? commandBursts = null,
    ICooperativeFleets? fleets = null,
    Action<PilotNotification>? notify = null,
    IPilotSpaceBoarding? spaceBoarding = null
)
{
    private const long GateArrivalWindow = FlightTravel.ArrivalDurationTicks * TimeSpan.TicksPerSecond;
    private const long GateDepartureWindow = FlightTravel.JumpDurationTicks * TimeSpan.TicksPerSecond;

    // Use the maxSelfDestruct distance from build 3662168 appConst for nearby notices.
    private const double SelfDestructNoticeRange = 15_000;
    private FlightNpcScene? _npcScene;
    private FlightDroneScene? _droneScene;
    private ShipContact[] _peers = [];
    private readonly HashSet<long> _cloakedPeers = [];
    private readonly Dictionary<long, long> _peerOrderSequences = new();
    private readonly Dictionary<long, long> _gateArrivals = new();
    private readonly Dictionary<long, long> _gateDepartures = new();
    private long? _observingSince;
    private long _latestGateObservation;
    private StaticSpaceObject[] _visibleAsteroids = [];
    private IReadOnlyList<StaticSpaceObject>? _asteroidSource;
    private IReadOnlyList<StaticSpaceObject> _objects = objects;
    private (long Id, StaticSpaceObject? Target) _lastFixedApproachTarget;
    private IReadOnlyList<StaticSpaceObject> _anomalies = [];
    private IReadOnlyList<StaticSpaceObject> _structures = [];
    private WreckContact[] _wrecks = [];
    private MissileContact[] _missiles = [];
    private readonly Dictionary<long, BreacherApplication[]> _breacherApplications = [];
    private readonly Dictionary<long, MoonSurveyProbeBall> _moonSurveyProbes = [];
    private DoomsdayFieldContact[] _doomsdayFields = [];

    private FlightNpcScene Npcs => _npcScene ??= new(space, clock, encounters, effects, update, send);
    private FlightDroneScene Drones => _droneScene ??= new(space, clock, drones, update);

    internal IReadOnlyList<StaticSpaceObject> VisibleAsteroids => _visibleAsteroids;

    internal IReadOnlyList<StaticSpaceObject> Objects
    {
        get => _objects;
        private set
        {
            _objects = value;
            _asteroidSource = null;
            _lastFixedApproachTarget = default;
        }
    }
    internal IReadOnlyList<NpcContact> VisibleNpcs => Npcs.Contacts;
    internal IReadOnlyList<WreckContact> VisibleWrecks => _wrecks;
    internal IReadOnlyList<MissileContact> VisibleMissiles => _missiles;
    internal IReadOnlyList<ShipContact> VisiblePeers => _peers;
    internal IReadOnlyList<DroneContact> VisibleDrones => Drones.Contacts;
    internal (int Arrivals, int Departures, int Cloaks) RetainedPeerEvents =>
        (_gateArrivals.Count, _gateDepartures.Count, _cloakedPeers.Count);

    internal IEnumerable<BallMotion> DiagnosticMotion(FlightSceneContext context) =>
        VisibleObjects(context)
            .Select(body => new BallMotion(body.Id, body.Position, SpacePosition.Zero))
            .Concat(
                _peers
                    .Where(peer => peer.Pilot.Position is not null)
                    .Select(peer => new BallMotion(peer.Pilot.ShipId, peer.Pilot.Position!, peer.Velocity))
            )
            .Concat(Npcs.Contacts.Select(npc => new BallMotion(npc.Id, npc.Position, npc.Navigation?.Velocity ?? SpacePosition.Zero)))
            .Concat(Drones.Contacts.Select(drone => new BallMotion(drone.Id, drone.Position, drone.Velocity)))
            .Concat(_wrecks.Select(wreck => new BallMotion(wreck.Id, wreck.Position, SpacePosition.Zero)))
            .Concat(_missiles.Select(missile => new BallMotion(missile.Id, missile.Flight.Position, missile.Flight.Velocity)));

    internal void RefreshNpcs(FlightSceneContext context) => Npcs.RefreshNpcs(context);

    internal void RefreshDrones(FlightSceneContext context) => Drones.RefreshDrones(context);

    internal void ResetStructureObservers()
    {
        _peers = [];
        _peerOrderSequences.Clear();
        _cloakedPeers.Clear();
        _gateArrivals.Clear();
        _gateDepartures.Clear();
        Npcs.Clear();
        Drones.Reset();
    }

    internal void NotifyNpcWeapon(long npcId, NpcWeaponContact weapon) => Npcs.NotifyNpcWeapon(npcId, weapon);

    internal void NotifyHealth(ShipHealth current) => Npcs.NotifyHealth(current);

    internal void StopNpcWeapons(long destroyed) => Npcs.StopNpcWeapons(destroyed);

    internal bool NpcInWarp(long id) => Npcs.InWarp(id);

    internal void ReplaceObjects(IReadOnlyList<StaticSpaceObject> destination) => Objects = destination;

    internal void ForgetMissiles()
    {
        foreach (var missile in _missiles.Where(m => !m.Cosmetic && !m.Flight.Orphaned))
        {
            update(new DestinyCommand.AttackIndicator(missile.SourceShipId, missile.Id, missile.TargetId, false));
        }
        _missiles = [];
        _breacherApplications.Clear();
    }

    internal void LeaveSpace()
    {
        Objects = Objects.ExceptBy(_anomalies.Select(o => o.Id), o => o.Id).ToArray();
        _anomalies = [];
        if (_doomsdayFields.Length != 0)
        {
            Objects = Objects.Where(body => body.TypeId != DoomsdayFieldRules.BeaconType).ToArray();
            _doomsdayFields = [];
        }
        _peers = [];
        _peerOrderSequences.Clear();
        _cloakedPeers.Clear();
        _gateArrivals.Clear();
        _gateDepartures.Clear();
        _observingSince = null;
        _latestGateObservation = 0;
        _visibleAsteroids = [];
        ForgetMissiles();
        _moonSurveyProbes.Clear();
        Npcs.Clear();
        _wrecks = [];
    }

    internal TargetContact? FindTarget(FlightSceneContext context, long id)
    {
        if (!context.CanTarget || context.ShieldHarmonic > 0)
        {
            return null;
        }
        if (space.TetherProtected(id))
        {
            return null;
        }
        if (space.FindTargetablePeer(context.Pilot.SystemId, context.EntityId, context.Position, id) is { } ship)
        {
            return ship.ShieldHarmonic > 0 ? null : new(id, ship.Pilot.ShipTypeId, ship.Pilot.Position!, ship.Pilot.Flight.ShipRadius);
        }
        if (FindVisibleVacantShip(context, id) is { } vacant)
        {
            return new(id, vacant.TypeId, vacant.Position, vacant.Flight.ShipRadius);
        }
        if (Npcs.Contacts.FirstOrDefault(n => n.Id == id && n.Warp is null && n.Role != NpcRole.Sentry) is { } npc)
        {
            return new(id, npc.TypeId, npc.Position, npc.Radius);
        }
        if (Drones.Contacts.FirstOrDefault(d => d.Id == id && d.RecallWarp is null) is { } drone)
        {
            return new(id, drone.Profile.TypeId, drone.Position, drone.Profile.Radius);
        }
        if (
            _wrecks.FirstOrDefault(w => w.Id == id) is { } wreck
            && wreck.Orbital?.State != Eden.Gameplay.Planetary.PlanetaryOrbitalState.ShieldReinforce
        )
        {
            return new(id, wreck.TypeId, wreck.Position, wreck.Radius);
        }
        return
            VisibleObjects(context)
                .FirstOrDefault(o =>
                    o.Id == id
                    && (
                        o.Structure is { } structure && Eden.Gameplay.Structures.StructureCombatRules.Vulnerable(structure.State)
                        || o.SkyhookSilo is { Vulnerable: true }
                        || MiningDefinitions.IsResource(o.CategoryId, o.GroupId)
                        || o.GroupId == Eden.Gameplay.Sovereignty.SovereigntyRules.HubGroupId
                        || o.GroupId == Eden.Gameplay.Sovereignty.SovereigntyWarfareRules.CommandNodeGroupId
                        || o.CynoDeployable is not null
                        || HackingRules.IsContainer(o.Id)
                        || IncursionObjectIds.IsArray(o.Id)
                    )
                )
                is { } targetObject
            ? new(id, targetObject.TypeId, targetObject.Position, targetObject.Radius)
            : null;
    }

    private VacantShipContact? FindVisibleVacantShip(FlightSceneContext context, long id) =>
        spaceBoarding is not null && context.Position is { } origin && _peers.Any(peer => peer.Pilot.ShipId == id)
            ? spaceBoarding.Find(context.Pilot.SystemId, origin, id)
            : null;

    internal PilotWeaponTarget? FindPilotWeaponTarget(FlightSceneContext context, long id) =>
        context.CanTarget
        && context.ShieldHarmonic <= 0
        && !space.TetherProtected(id)
        && space.FindTargetablePeer(context.Pilot.SystemId, context.EntityId, context.Position, id) is { ShieldHarmonic: <= 0 } ship
            ? new(id, ship.Velocity)
            : null;

    private static bool IsPublicFieldObject(StaticSpaceObject item) =>
        item.TypeId == MiningPollutionRules.TypeId
        || MiningDefinitions.IsResource(item.CategoryId, item.GroupId) && !MissionMiningRules.IsDeposit(item.Id);

    private StaticSpaceObject[] VisibleObjects(FlightSceneContext context) =>
        Objects
            .AsValueEnumerable()
            .Where(o =>
                !(MiningDefinitions.IsResource(o.CategoryId, o.GroupId) || o.TypeId == MiningPollutionRules.TypeId)
                || (context.Position is { } position && position.DistanceTo(o.Position) <= AsteroidDefinitions.VisibilityRange)
            )
            .ToArray();

    private MissileContact[] ReadMissiles(FlightSceneContext context) =>
        context.Position is not { } position
            ? []
            : (missiles?.List(context.Pilot.SystemId) ?? [])
                .Where(m => position.DistanceTo(m.Flight.Position) <= NpcEncounterDefinitions.VisibilityRange)
                .ToArray();

    internal int MoonSurveyCount => _moonSurveyProbes.Count;

    internal void AddMoonSurveyProbe(DockedPilot pilot, MoonSurveyLaunch survey)
    {
        MoonSurveyProbeBall ball = new(survey, pilot.PilotId, pilot.CorpId, survey.Position);
        int stamp = space.Stamp(clock);
        var addition = Ballpark.AddMoonSurveyProbe(ball, stamp);
        _moonSurveyProbes.Add(survey.Id, ball);
        send(new(stamp, new DestinyCommand.AddBalls(addition)));
    }

    internal MoonSurveyLaunch[] TakeCompletedMoonSurveys(long now)
    {
        if (_moonSurveyProbes.Count == 0)
        {
            return [];
        }
        var completed = _moonSurveyProbes
            .Values.Select(ball => ball.Survey)
            .Where(survey => survey.ReadyAt <= now)
            .OrderByDescending(survey => survey.Id)
            .ToArray();
        foreach (var survey in completed)
        {
            _moonSurveyProbes.Remove(survey.Id);
            send(new(space.Stamp(clock), new DestinyCommand.RemoveBall(survey.Id, false)));
        }
        return completed;
    }

    private MoonSurveyProbeBall[] MoonSurveyProbes(long now) =>
        _moonSurveyProbes
            .Values.Where(ball => ball.Survey.ReadyAt > now)
            .Select(ball =>
            {
                var motion = ball.Survey.Motion;
                double seconds = Math.Max(0L, now - motion.StartedAt) / (double)TimeSpan.TicksPerSecond;
                return ball with { Position = ball.Position + motion.Velocity * seconds };
            })
            .ToArray();

    internal void RefreshMissiles(FlightSceneContext context)
    {
        if (!context.InBallpark)
        {
            return;
        }
        var current = ReadMissiles(context);
        foreach (var departed in _missiles.ExceptBy(current.Select(m => m.Id), m => m.Id))
        {
            if (!departed.Cosmetic)
            {
                update(new DestinyCommand.AttackIndicator(departed.SourceShipId, departed.Id, departed.TargetId, false));
            }
            update(new DestinyCommand.RemoveBall(departed.Id, missiles?.Impacted(departed.Id) == true));
        }
        var added = current.ExceptBy(_missiles.Select(m => m.Id), m => m.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddMissiles(added, space.Stamp(clock))));
            foreach (var missile in added.Where(m => !m.Cosmetic && !m.Flight.Orphaned))
            {
                update(new DestinyCommand.AttackIndicator(missile.SourceShipId, missile.Id, missile.TargetId, true));
            }
        }
        foreach (var missile in current)
        {
            var previous = _missiles.FirstOrDefault(m => m.Id == missile.Id);
            if (previous is not null && previous.Flight.ElapsedSeconds != missile.Flight.ElapsedSeconds)
            {
                var position = missile.Flight.Position;
                var velocity = missile.Flight.Velocity;
                update(new DestinyCommand.SetBallPosition(missile.Id, position.X, position.Y, position.Z));
                update(new DestinyCommand.SetBallVelocity(missile.Id, velocity.X, velocity.Y, velocity.Z));
            }
            if (previous is not null && missile.Flight.Orphaned && !previous.Flight.Orphaned)
            {
                if (!missile.Cosmetic)
                {
                    update(new DestinyCommand.AttackIndicator(missile.SourceShipId, missile.Id, missile.TargetId, false));
                }
                var point = missile.Flight.Goto;
                update(new DestinyCommand.GotoPoint(missile.Id, point.X, point.Y, point.Z));
            }
        }
        _missiles = current;
        RefreshBreacherApplications(context);
    }

    private void RefreshBreacherApplications(FlightSceneContext context)
    {
        if (missiles is null || context.Observer is not null)
        {
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var entries = missiles.BreacherApplications(context.Pilot.SystemId);
        if (entries.Count == 0 && _breacherApplications.Count == 0)
        {
            return;
        }
        var applications = entries
            .Where(entry => entry.ExpiresAt > now && (entry.TargetId == context.EntityId || entry.AttackerId == context.Pilot.PilotId))
            .GroupBy(entry => entry.TargetId)
            .ToDictionary(group => group.Key, group => group.ToArray());
        foreach (long target in _breacherApplications.Keys.Except(applications.Keys).ToArray())
        {
            _breacherApplications.Remove(target);
            update(new DestinyCommand.DotVictimUpdated(target, []));
        }
        foreach (var (target, current) in applications)
        {
            if (!_breacherApplications.TryGetValue(target, out var previous) || !previous.SequenceEqual(current))
            {
                _breacherApplications[target] = current;
                update(new DestinyCommand.DotVictimUpdated(target, current));
            }
        }
    }

    internal StaticSpaceObject? FixedApproachTarget(long id)
    {
        if (id is <= 0 or > int.MaxValue)
        {
            return null;
        }
        if (_lastFixedApproachTarget.Id != id)
        {
            _lastFixedApproachTarget = (id, Objects.FirstOrDefault(body => body.Id == id && (body.IsGlobal || body.AgentId == id)));
        }
        return _lastFixedApproachTarget.Target;
    }

    internal StaticSpaceObject? NavigationTarget(FlightSceneContext context, long id)
    {
        if (id == context.Pilot.ShipId || context.Position is not { } position)
        {
            return null;
        }
        var target =
            VisibleObjects(context).FirstOrDefault(o => o.Id == id && o.TypeId != MiningPollutionRules.TypeId)
            ?? (
                space
                    .Peers(context.Pilot)
                    .FirstOrDefault(s => s.Pilot.ShipId == id && s.Warp is null && s.AlignTo is null && s.DepartureGate is null)
                    is { } peer
                    ? new StaticSpaceObject(
                        peer.Pilot.ShipId,
                        peer.Pilot.ShipTypeId,
                        peer.Pilot.ShipGroupId,
                        peer.Pilot.ShipCategoryId,
                        checked((int)peer.Pilot.PilotId),
                        peer.Pilot.Position!,
                        peer.Pilot.Flight.ShipRadius
                    )
                    : null
            )
            ?? (
                FindVisibleVacantShip(context, id) is { } vacant
                    ? new StaticSpaceObject(
                        id,
                        vacant.TypeId,
                        vacant.GroupId,
                        vacant.CategoryId,
                        0,
                        vacant.Position,
                        vacant.Flight.ShipRadius
                    )
                    : null
            )
            ?? (
                Npcs.Contacts.FirstOrDefault(n => n.Id == id) is { } npc
                    ? new(npc.Id, npc.TypeId, npc.GroupId, npc.CategoryId, npc.CorporationId, npc.Position, npc.Radius)
                : Drones.Contacts.FirstOrDefault(d => d.Id == id) is { } drone
                    ? new(
                        drone.Id,
                        drone.Profile.TypeId,
                        DroneRules.CombatDroneGroup,
                        (int)InventoryCategory.Drone,
                        checked((int)drone.PilotId),
                        drone.Position,
                        drone.Profile.Radius
                    )
                : _wrecks.FirstOrDefault(w => w.Id == id) is { } wreck
                    ? new(
                        wreck.Id,
                        wreck.TypeId,
                        wreck.GroupId,
                        wreck.CategoryId,
                        checked((int)wreck.OwnerId),
                        wreck.Position,
                        wreck.Radius
                    )
                : null
            );
        return target is not null && position.DistanceTo(target.Position) <= NavigationDefinitions.MaximumTargetDistance ? target : null;
    }

    private WreckContact[] ReadWrecks(FlightSceneContext context) =>
        context.Position is not { } position
            ? []
            : (wrecks?.List(context.Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) ?? [])
                .Where(w =>
                    w.SystemId == context.Pilot.SystemId
                    && (w.PlanetId.HasValue || position.DistanceTo(w.Position) <= WreckDefinitions.VisibilityRange)
                )
                .Select(wreck => WithLootRights(context, wreck))
                .ToArray();

    private WreckContact WithLootRights(FlightSceneContext context, WreckContact wreck) =>
        wreck.PlanetId is null
        && context.Pilot.Identity.Fleet is { FleetId: var fleet }
        && fleets?.CanShareLoot(context.Pilot.PilotId, wreck.OwnerId, wreck.SystemId) == true
            ? wreck with
            {
                LootFleetId = fleet,
            }
            : wreck;

    internal void AddWreck(FlightSceneContext context, WreckContact contact)
    {
        if (context.InBallpark && contact.SystemId == context.Pilot.SystemId && !_wrecks.Any(wreck => wreck.Id == contact.Id))
        {
            _wrecks = [.. _wrecks, contact];
            update(new DestinyCommand.AddBalls(Ballpark.AddWrecks([contact], space.Stamp(clock))));
        }
    }

    internal void RefreshWrecks(FlightSceneContext context)
    {
        if (!context.InBallpark)
        {
            return;
        }
        var current = ReadWrecks(context);
        foreach (var departed in _wrecks.ExceptBy(current.Select(w => w.Id), w => w.Id))
        {
            update(new DestinyCommand.RemoveBall(departed.Id, false));
        }
        var added = current.ExceptBy(_wrecks.Select(w => w.Id), w => w.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddWrecks(added, space.Stamp(clock))));
        }
        foreach (var wreck in current)
        {
            if (_wrecks.FirstOrDefault(w => w.Id == wreck.Id) is { } previous && previous != wreck)
            {
                if (previous.TypeId != wreck.TypeId)
                {
                    update(new DestinyCommand.RemoveBall(wreck.Id, false));
                    update(new DestinyCommand.AddBalls(Ballpark.AddWrecks([wreck], space.Stamp(clock))));
                }
                else
                {
                    if (
                        previous with { Orbital = wreck.Orbital } != wreck
                        || previous.Orbital?.State != wreck.Orbital?.State
                        || previous.Orbital?.EndsAt != wreck.Orbital?.EndsAt
                    )
                    {
                        update(new DestinyCommand.OnSlimItemChange(wreck.Id, Ballpark.WreckSlim(wreck)));
                    }
                    if (wreck.Orbital?.Health is { } health && previous.Orbital?.Health != health)
                    {
                        update(new DestinyCommand.OnDamageStateChange(wreck.Id, health.DamageState()));
                    }
                    bool fixedInSpace = CargoContainerAnchorRules.IsFixed(wreck.AnchorState);
                    if (fixedInSpace != CargoContainerAnchorRules.IsFixed(previous.AnchorState))
                    {
                        update(new DestinyCommand.SetBallFree(wreck.Id, !fixedInSpace));
                    }
                    if (previous.Position != wreck.Position)
                    {
                        update(new DestinyCommand.SetBallPosition(wreck.Id, wreck.Position.X, wreck.Position.Y, wreck.Position.Z));
                    }
                }
            }
        }
        _wrecks = current;
    }

    internal void RefreshAnomalies(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> objects)
    {
        if (_anomalies.SequenceEqual(objects))
        {
            return;
        }
        var previous = _anomalies;
        Objects = Objects.ExceptBy(previous.Select(o => o.Id), o => o.Id).Concat(objects).ToArray();
        _anomalies = objects;
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.ExceptBy(objects.Select(o => o.Id), o => o.Id))
        {
            update(new DestinyCommand.RemoveBall(removed.Id, false));
        }
        var before = previous.ToDictionary(o => o.Id);
        foreach (var changed in objects.Where(o => before.TryGetValue(o.Id, out var old) && old != o))
        {
            update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
        }
        var added = objects.ExceptBy(previous.Select(o => o.Id), o => o.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
        }
    }

    internal void RefreshAsteroids(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> asteroids)
    {
        // Resident fields publish immutable lists; scene replacement clears the cached source.
        if (!ReferenceEquals(_asteroidSource, asteroids))
        {
            Objects = Objects.Where(o => !IsPublicFieldObject(o)).Concat(asteroids).ToArray();
            _asteroidSource = asteroids;
        }
        // Movement can cross visibility boundaries even when the field is unchanged.
        RefreshVisibleAsteroids(context);
    }

    internal void RefreshShipcaster(FlightSceneContext context, StaticSpaceObject contact)
    {
        var previous = Objects.FirstOrDefault(body => body.Id == contact.Id);
        if (
            ReferenceEquals(previous, contact)
            || previous?.Shipcaster is { } state && contact.Shipcaster is { } current && state.SameState(current)
        )
        {
            return;
        }
        Objects = previous is null ? [.. Objects, contact] : Objects.Select(body => body.Id == contact.Id ? contact : body).ToArray();
        if (context.InBallpark)
        {
            update(
                previous is null
                    ? new DestinyCommand.AddBalls(Ballpark.AddObjects([contact], space.Stamp(clock)))
                    : new DestinyCommand.OnSlimItemChange(contact.Id, new StaticSlimItem(contact))
            );
        }
    }

    internal void RefreshStructures(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> structures)
    {
        if (ReferenceEquals(_structures, structures) || _structures.SequenceEqual(structures))
        {
            return;
        }
        var previous = Objects.Where(IsStructureContact).ToDictionary(o => o.Id);
        Objects = Objects.Where(o => !IsStructureContact(o)).Concat(structures).ToArray();
        _structures = structures;
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.Values.ExceptBy(structures.Select(o => o.Id), o => o.Id))
        {
            update(
                new DestinyCommand.RemoveBall(
                    removed.Id,
                    removed.Structure is { State: not Eden.Gameplay.Structures.StructureState.Unanchored }
                )
            );
        }
        var added = structures.ExceptBy(previous.Keys, o => o.Id).ToArray();
        var addedFields = added.Where(body => body.StarbaseForceField is not null).ToArray();
        if (addedFields.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(addedFields, space.Stamp(clock))));
        }
        foreach (var changed in structures)
        {
            if (!previous.TryGetValue(changed.Id, out var old) || old == changed)
            {
                continue;
            }
            if (changed.StarbaseTower is not null && changed.Position != old.Position)
            {
                update(new DestinyCommand.SetBallPosition(changed.Id, changed.Position.X, changed.Position.Y, changed.Position.Z));
            }
            if (changed.StarbaseTower is not null && changed.Solid != old.Solid)
            {
                update(new DestinyCommand.SetBallFree(changed.Id, !changed.Solid));
            }
            if (changed.StarbaseForceField is { } field && field != old.StarbaseForceField)
            {
                update(
                    new DestinyCommand.SetBallHarmonic(
                        changed.Id,
                        field.Harmonic,
                        field.AccessCorporationId ?? -1,
                        field.AccessAllianceId ?? -1,
                        Field: true
                    )
                );
            }
            update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
            if (Ballpark.StructureDamage(changed) is { } damage)
            {
                update(new DestinyCommand.OnDamageStateChange(changed.Id, damage));
            }
        }
        var otherAdditions = added.Where(body => body.StarbaseForceField is null).ToArray();
        if (otherAdditions.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(otherAdditions, space.Stamp(clock))));
        }
    }

    private static bool IsStructureContact(StaticSpaceObject body) =>
        body.Structure is not null || body.StarbaseTower is not null || body.StarbaseForceField is not null || body.SkyhookSilo is not null;

    internal void RefreshDoomsdayFields(FlightSceneContext context, IReadOnlyList<DoomsdayFieldContact> current)
    {
        if (!context.InBallpark || context.Position is not { } observer)
        {
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var visible = current
            .Where(field =>
                field.VisualAt <= now
                && field.VisualEndsAt > now
                && field.SourcePosition.DistanceTo(observer) <= NpcEncounterDefinitions.VisibilityRange
            )
            .ToArray();
        if (_doomsdayFields.SequenceEqual(visible))
        {
            return;
        }
        var removed = _doomsdayFields.ExceptBy(visible.Select(field => field.Id), field => field.Id).ToArray();
        var added = visible.ExceptBy(_doomsdayFields.Select(field => field.Id), field => field.Id).ToArray();
        _doomsdayFields = visible;
        Objects = Objects
            .Where(body => body.TypeId != DoomsdayFieldRules.BeaconType)
            .Concat(visible.Select(field => field.Beacon).OfType<StaticSpaceObject>())
            .ToArray();
        foreach (var field in removed)
        {
            if (!field.BeaconOnly)
            {
                DoomsdayFieldEffect(field, now, false);
            }
            if (field.Beacon is { } oldBeacon)
            {
                update(new DestinyCommand.RemoveBall(oldBeacon.Id, false));
            }
        }
        var beacons = added.Select(field => field.Beacon).OfType<StaticSpaceObject>().ToArray();
        if (beacons.Length != 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(beacons, space.Stamp(clock))));
        }
        foreach (var field in added)
        {
            if (!field.BeaconOnly)
            {
                DoomsdayFieldEffect(field, now, true);
            }
        }
    }

    private void DoomsdayFieldEffect(DoomsdayFieldContact field, long now, bool start)
    {
        Dictionary<string, object?>? graphic = null;
        double duration = 10_000;
        if (start && field.StartOffset is { } first && field.EndOffset is { } second)
        {
            double progress = Math.Clamp((now - field.VisualAt) / (double)(field.VisualEndsAt - field.VisualAt), 0, 1);
            var current = first + (second - first) * progress;
            duration = (field.VisualEndsAt - now) / (double)TimeSpan.TicksPerMillisecond;
            graphic = new()
            {
                ["startTargetOffset"] = new object?[] { current.X, current.Y, current.Z },
                ["endTargetOffset"] = new object?[] { second.X, second.Y, second.Z },
                ["duration"] = duration,
            };
        }
        update(
            new DestinyCommand.TimedSpecialEffect(
                field.ShipId,
                field.ModuleId,
                field.TypeId,
                field.Beacon?.Id,
                0,
                DoomsdayFieldRules.Graphic(field.TypeId),
                true,
                start,
                false,
                duration,
                field.VisualAt,
                graphic
            )
        );
    }

    internal void RefreshCynos(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> current)
    {
        static bool Cyno(StaticSpaceObject body) =>
            body.GroupId is CapitalTravelRules.FieldGroup or CapitalTravelRules.CovertFieldGroup || body.CynoDeployable is not null;
        var previous = Objects.Where(Cyno).ToArray();
        if (previous.SequenceEqual(current))
        {
            return;
        }
        Objects = Objects.Where(body => !Cyno(body)).Concat(current).ToArray();
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.ExceptBy(current.Select(body => body.Id), body => body.Id))
        {
            update(new DestinyCommand.RemoveBall(removed.Id, false));
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        foreach (var changed in current)
        {
            if (
                previous.FirstOrDefault(prior => prior.Id == changed.Id)?.CynoDeployable is { } before
                && changed.CynoDeployable is { } after
            )
            {
                if (
                    before.Active != after.Active
                    || before.NextDecloakPingAt != after.NextDecloakPingAt
                    || before.InterdictionAnchoring != after.InterdictionAnchoring
                    || before.AnalysisBeacon != after.AnalysisBeacon
                )
                {
                    update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
                }
                if (before.InterdictionAnchoring is { } priorAnchor && after.InterdictionAnchoring is { } anchor && priorAnchor != anchor)
                {
                    if (priorAnchor.Fixed != anchor.Fixed)
                    {
                        update(new DestinyCommand.SetBallFree(changed.Id, !anchor.Fixed));
                        // An observer can miss an entire transition between scene updates.
                        // Its one-shot effect still applies the final color from the native Stop handler.
                        AnchorVisual(changed, anchor.Fixed, priorAnchor.Anchoring != anchor.Fixed, 1, now);
                    }
                    if (anchor.Anchoring != priorAnchor.Anchoring || anchor.StartedAt != priorAnchor.StartedAt)
                    {
                        ReplayAnchoring(changed, now);
                    }
                }
                if (
                    before.DamagedAt != after.DamagedAt
                    || before.Health.Remaining.Armor != after.Health.Remaining.Armor
                    || before.Health.Remaining.Structure != after.Health.Remaining.Structure
                )
                {
                    NotifyHealth(after.Health);
                }
            }
        }
        var added = current.ExceptBy(previous.Select(body => body.Id), body => body.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
            foreach (var body in added)
            {
                ReplayAnchoring(body, now);
            }
        }
    }

    private void ReplayAnchoring(StaticSpaceObject body, long now)
    {
        if (body.CynoDeployable?.InterdictionAnchoring is { Anchoring: bool anchoring } anchor && anchor.EndsAt > now)
        {
            double remaining = (anchor.EndsAt - now) / (double)TimeSpan.TicksPerMillisecond;
            AnchorVisual(body, anchoring, true, Math.Max(1, remaining), now);
        }
    }

    private void AnchorVisual(StaticSpaceObject body, bool anchoring, bool start, double duration, long now) =>
        update(
            new DestinyCommand.TimedSpecialEffect(
                body.Id,
                null,
                body.TypeId,
                null,
                null,
                anchoring ? "effects.AnchorDrop" : "effects.AnchorLift",
                false,
                start,
                false,
                duration,
                now
            )
        );

    internal void RefreshInterdiction(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> contacts)
    {
        var previous = Objects.Where(o => o.InterdictionRadius is not null).ToArray();
        if (previous.SequenceEqual(contacts))
        {
            return;
        }
        Objects = Objects.Where(o => o.InterdictionRadius is null).Concat(contacts).ToArray();
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.ExceptBy(contacts.Select(o => o.Id), o => o.Id))
        {
            bool detonated =
                removed.GroupId == InterdictionRules.WebificationProbeGroup
                && removed.InterdictionExpiresAt <= clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            update(new DestinyCommand.RemoveBall(removed.Id, detonated));
        }
        foreach (var changed in contacts.Where(o => previous.FirstOrDefault(p => p.Id == o.Id) is { } old && old != o))
        {
            update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
        }
        var added = contacts.ExceptBy(previous.Select(o => o.Id), o => o.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
        }
    }

    internal void RefreshAbyssal(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> contacts, bool playtest = false)
    {
        bool IsManaged(StaticSpaceObject body) => playtest ? AbyssalPlaytestRules.IsMarker(body.Id) : body.Abyssal is not null;
        var previous = Objects.Where(IsManaged).ToArray();
        if (previous.SequenceEqual(contacts))
        {
            return;
        }
        Objects = Objects.Where(body => !IsManaged(body)).Concat(contacts).ToArray();
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.ExceptBy(contacts.Select(o => o.Id), o => o.Id))
        {
            update(new DestinyCommand.RemoveBall(removed.Id, false));
        }
        foreach (var changed in contacts.Where(o => previous.FirstOrDefault(p => p.Id == o.Id) is { } old && old != o))
        {
            update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
        }
        var added = contacts.ExceptBy(previous.Select(o => o.Id), o => o.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
        }
    }

    internal void RefreshTravelFilaments(FlightSceneContext context, IReadOnlyList<StaticSpaceObject> contacts)
    {
        var previous = Objects.Where(o => o.TravelFilament is not null).ToArray();
        if (previous.SequenceEqual(contacts))
        {
            return;
        }
        Objects = Objects.Where(o => o.TravelFilament is null).Concat(contacts).ToArray();
        if (!context.InBallpark)
        {
            return;
        }
        foreach (var removed in previous.ExceptBy(contacts.Select(o => o.Id), o => o.Id))
        {
            update(new DestinyCommand.RemoveBall(removed.Id, false));
        }
        foreach (var changed in contacts.Where(o => previous.FirstOrDefault(p => p.Id == o.Id) is { } old && old != o))
        {
            update(new DestinyCommand.OnSlimItemChange(changed.Id, new StaticSlimItem(changed)));
        }
        var added = contacts.ExceptBy(previous.Select(o => o.Id), o => o.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
        }
    }

    internal void RefreshVisibleAsteroids(FlightSceneContext context)
    {
        if (!context.InBallpark)
        {
            return;
        }
        var current = Objects
            .AsValueEnumerable()
            .Where(o =>
                IsPublicFieldObject(o)
                && context.Position is { } position
                && position.DistanceTo(o.Position) <= AsteroidDefinitions.VisibilityRange
            )
            .ToArray();
        foreach (var departed in _visibleAsteroids.ExceptBy(current.Select(o => o.Id), o => o.Id))
        {
            update(new DestinyCommand.RemoveBall(departed.Id, false));
        }
        var added = current.ExceptBy(_visibleAsteroids.Select(o => o.Id), o => o.Id).ToArray();
        if (added.Length > 0)
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, space.Stamp(clock))));
        }
        _visibleAsteroids = current;
    }

    internal void ApplyCourse(FlightSceneContext context, ShipContact ship)
    {
        void Send(DestinyCommand command)
        {
            send(new(ship.Stamp, command));
            if (ship.Pilot.ShipId == context.Pilot.ShipId)
            {
                space.RecordOrder(context.Pilot.ShipId, new(ship.Stamp, command));
            }
        }
        long id = ship.Pilot.ShipId;
        if (ship.AlignTo is { } end)
        {
            // Destiny keeps the existing motion and turn history when it starts alignment.
            Send(new DestinyCommand.SetSpeedFraction(id, 1d));
            Send(new DestinyCommand.WarpTo(id, end.X, end.Y, end.Z, 0d, ship.WarpFactor));
            return;
        }
        if (ship.Heading is null)
        {
            Send(new DestinyCommand.Stop(id));
        }
        else
        {
            if (ship.FollowRange is double range)
            {
                Send(new DestinyCommand.Follow(ship.FollowMode, id, ship.FollowTargetId, range));
            }
            else if (ship.DestinationPoint is { } point)
            {
                Send(new DestinyCommand.GotoPoint(id, point.X, point.Y, point.Z));
            }
            else
            {
                Send(new DestinyCommand.GotoDirection(id, ship.Heading.X, ship.Heading.Y, ship.Heading.Z));
            }
            Send(new DestinyCommand.SetSpeedFraction(id, ship.SpeedFraction));
        }
    }

    internal void SnapshotStructure(FlightSceneContext context) => Snapshot(context, Peers(context), null);

    internal void Snapshot(FlightSceneContext context, ShipContact[] peers, ShipContact? own)
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        bool entering = _observingSince is null;
        _observingSince ??= now;
        PruneGateEvents(context.Pilot.SystemId, now);
        peers = IncludeVacantShips(context, peers);
        _peers = peers;
        _peerOrderSequences.Clear();
        foreach (var peer in peers)
        {
            _peerOrderSequences[peer.Pilot.ShipId] = space.ReadOrders(peer.Pilot.ShipId).Sequence;
        }
        // Destiny applies the stream at its header tick. Keep the owner sample and snapshot on that tick.
        int stamp = own?.Stamp ?? space.Stamp(clock);
        var visible = VisibleObjects(context);
        Npcs.Capture(context);
        _wrecks = ReadWrecks(context);
        _missiles = ReadMissiles(context);
        Drones.Capture(context);
        _visibleAsteroids = visible.Where(IsPublicFieldObject).ToArray();
        var snapshot = own is null
            ? Ballpark.StructureSnapshot(
                context.EntityId,
                context.Pilot.SystemId,
                stamp,
                visible,
                peers,
                Npcs.Contacts,
                _wrecks,
                _missiles,
                Drones.Contacts
            )
            : Ballpark.Snapshot(own, stamp, visible, peers, Npcs.Contacts, _wrecks, _missiles, Drones.Contacts, MoonSurveyProbes(now)) with
            {
                Boosts = SkyhookShipLinkRules.AppendEffects(
                    DbuffEntry.WithCloakStabilization(
                        commandBursts?.Incoming(own.Pilot.ShipId, now) ?? [],
                        space.SpatialStatus(own.Pilot.ShipId).CloakStabilizedUntil,
                        now
                    ),
                    context.SkyhookRaidLinkUntil,
                    now
                ),
            };
        send(new(stamp, new DestinyCommand.SetState(snapshot)));
        _breacherApplications.Clear();
        RefreshBreacherApplications(context);
        foreach (var body in visible)
        {
            ReplayAnchoring(body, now);
        }
        Drones.ReplayActivities();
        Npcs.Replay();
        foreach (var missile in _missiles.Where(m => !m.Cosmetic && !m.Flight.Orphaned))
        {
            update(new DestinyCommand.AttackIndicator(missile.SourceShipId, missile.Id, missile.TargetId, true));
        }
        if (own is not null)
        {
            effects.Replay(own, null);
        }
        foreach (var peer in peers)
        {
            effects.Replay(peer, null);
            if (!entering)
            {
                ObserveGateArrival(peer, now);
                ObserveGateDeparture(peer, now);
            }
        }
        PruneCloakedPeers(context.Pilot.SystemId);
        if (own is not null && (own.Warp is not null || own.AlignTo is not null))
        {
            effects.WarpEffect(context.Pilot.ShipId, true);
        }
    }

    internal void CorrectPosition(long id, SpacePosition position, SpacePosition velocity, int stamp) =>
        FlightEffects.CorrectPosition(send, id, position, velocity, stamp);

    private ShipContact[] Peers(FlightSceneContext context) => space.Peers(context.Pilot.SystemId, context.EntityId, context.Position);

    private ShipContact[] IncludeVacantShips(FlightSceneContext context, ShipContact[] peers)
    {
        if (spaceBoarding is null || context.Position is not { } position)
        {
            return peers;
        }
        int stamp = space.Stamp(clock);
        var vacant = spaceBoarding.List(context.Pilot.SystemId, position);
        return vacant.Count == 0
            ? peers
            : peers
                .Concat(
                    vacant
                        .Where(hull => hull.Id != context.EntityId)
                        .Select(hull => ShipContact.FromVacant(hull, context.Pilot.SystemId, stamp))
                )
                .DistinctBy(ship => ship.Pilot.ShipId)
                .ToArray();
    }

    internal void ApplySpaceBoarding(FlightSceneContext context, SpaceBoardingResult result, long departed, ShipContact arrival)
    {
        if (_peers.Any(ship => ship.Pilot.ShipId == arrival.Pilot.ShipId))
        {
            PresentOccupancy(context, arrival);
        }
        else
        {
            update(new DestinyCommand.AddBalls(Ballpark.AddShip(arrival, arrival.Stamp)));
        }
        _peerOrderSequences.Remove(arrival.Pilot.ShipId);
        _peers = _peers.Where(ship => ship.Pilot.ShipId != arrival.Pilot.ShipId).ToArray();
        if (result.Vacated is { } hull)
        {
            var vacancy = ShipContact.FromVacant(hull, arrival.Pilot.SystemId, arrival.Stamp);
            PresentOccupancy(context, vacancy);
            _peers = [.. _peers, vacancy];
            _peerOrderSequences[departed] = 0;
        }
        else
        {
            update(new DestinyCommand.RemoveBall(departed, result.DestroyedDeparture));
        }
    }

    private void PresentOccupancy(FlightSceneContext context, ShipContact ship)
    {
        long id = ship.Pilot.ShipId;
        var flight = ship.Pilot.Flight;
        void Send(DestinyCommand command) => send(new(ship.Stamp, command));
        Send(new DestinyCommand.SetBallInteractive(id, !ship.Vacant));
        if (ship.Warp is null && ship.Heading is null)
        {
            Send(new DestinyCommand.Stop(id));
        }
        Send(new DestinyCommand.OnSlimItemChange(id, new ShipSlimItem(ship)));
        if (ship.Warp is not null)
        {
            // Use the existing warp resynchronization for a peer that already departed before this refresh.
            Send(new DestinyCommand.AddBalls(Ballpark.AddShip(ship, ship.Stamp)));
            return;
        }
        Send(new DestinyCommand.SetBallMass(id, flight.Mass));
        Send(new DestinyCommand.SetBallAgility(id, flight.Agility));
        Send(new DestinyCommand.SetMaxSpeed(id, flight.MaxSpeed));
        CorrectPosition(id, ship.Pilot.Position!, ship.Velocity, ship.Stamp);
        if (ship.Heading is not null || ship.AlignTo is not null)
        {
            ApplyCourse(context, ship.ForObserver());
        }
        if (ship.Health is { } health)
        {
            NotifyHealth(health);
        }
    }

    internal void NotifyPeerSelfDestructLoss(FlightSceneContext context, long shipId)
    {
        if (Array.Find(_peers, peer => peer.Pilot.ShipId == shipId) is { } peer && IsNearSelfDestruct(context, peer))
        {
            notify?.Invoke(new PeerSelfDestructMessage(PeerSelfDestructNotice.Completed, peer.Pilot.PilotId, peer.Pilot.ShipTypeId));
        }
    }

    private static bool IsNearSelfDestruct(FlightSceneContext context, ShipContact ship) =>
        context.Position is { } viewer && ship.Pilot.Position is { } source && viewer.DistanceTo(source) <= SelfDestructNoticeRange;

    internal void RefreshPeers(FlightSceneContext context)
    {
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        PruneGateEvents(context.Pilot.SystemId, now);
        foreach (var arrival in space.GateArrivals(context.Pilot.SystemId, context.EntityId, context.Position))
        {
            ObserveGateArrival(arrival, now);
        }
        var current = IncludeVacantShips(context, Peers(context));
        var previousById = _peers.ToDictionary(ship => ship.Pilot.ShipId);
        foreach (var departed in _peers.ExceptBy(current.Select(ship => ship.Pilot.ShipId), ship => ship.Pilot.ShipId))
        {
            if (space.IsCloaked(departed.Pilot.ShipId))
            {
                _cloakedPeers.Add(departed.Pilot.ShipId);
                update(new DestinyCommand.CloakBall(departed.Pilot.ShipId, space.IsGateCloaked(departed.Pilot.ShipId)));
                update(
                    new DestinyCommand.SpecialEffect(departed.Pilot.ShipId, null, null, null, null, "effects.Cloak", false, true, false)
                );
            }
            update(new DestinyCommand.RemoveBall(departed.Pilot.ShipId, health?.WasDestroyed(departed.Pilot.ShipId) == true));
            _peerOrderSequences.Remove(departed.Pilot.ShipId);
        }
        // Native Destiny predicts the common movement and collisions between stamped course changes.
        // Absolute position setters collapse its interpolation interval and are reserved for recovery.
        foreach (var ship in current)
        {
            var previous = previousById.GetValueOrDefault(ship.Pilot.ShipId);
            if (previous is null)
            {
                // AddBalls takes a single chunk. Replacing the entire park resets the observer's origin.
                update(new DestinyCommand.AddBalls(Ballpark.AddShip(ship.ForObserver(), context.SimulatedStamp)));
                if (_cloakedPeers.Remove(ship.Pilot.ShipId))
                {
                    update(new DestinyCommand.UncloakBall(ship.Pilot.ShipId));
                    update(
                        new DestinyCommand.SpecialEffect(ship.Pilot.ShipId, null, null, null, null, "effects.Uncloak", false, true, false)
                    );
                }
                _peerOrderSequences[ship.Pilot.ShipId] = space.ReadOrders(ship.Pilot.ShipId).Sequence;
                effects.Replay(ship, null);
                ObserveGateArrival(ship, now);
                ObserveGateDeparture(ship, now);
                if (ship.Arriving)
                {
                    effects.ArrivalEffect(ship.Pilot.ShipId);
                }
                // The client plays the arrival flash when it loads a ship already in warp.
                continue;
            }
            ObserveGateArrival(ship, now);
            ObserveGateDeparture(ship, now);
            effects.Replay(ship, previous);
            if (ship.Vacant != previous.Vacant || ship.Pilot.PilotId != previous.Pilot.PilotId)
            {
                PresentOccupancy(context, ship);
                _peerOrderSequences[ship.Pilot.ShipId] = space.ReadOrders(ship.Pilot.ShipId).Sequence;
                continue;
            }
            if (ship.ShieldHarmonic != previous.ShieldHarmonic)
            {
                update(
                    new DestinyCommand.SetBallHarmonic(
                        ship.Pilot.ShipId,
                        ship.ShieldHarmonic,
                        ship.Pilot.CorpId,
                        ship.Pilot.AllianceId ?? -1
                    )
                );
            }
            bool selfDestructChanged = ship.SelfDestructTime != previous.SelfDestructTime;
            if (selfDestructChanged && IsNearSelfDestruct(context, ship))
            {
                long deadline = (ship.SelfDestructTime ?? previous.SelfDestructTime).GetValueOrDefault();
                var change = ship.SelfDestructTime is not null ? PeerSelfDestructNotice.Started : PeerSelfDestructNotice.Aborted;
                notify?.Invoke(new PeerSelfDestructMessage(change, ship.Pilot.PilotId, ship.Pilot.ShipTypeId, Math.Max(0, deadline - now)));
            }
            if (
                ship.Pilot.ShipTypeId != previous.Pilot.ShipTypeId
                || ship.DirtTime != previous.DirtTime
                || ship.Emblems != previous.Emblems
                || ship.TacticalStance != previous.TacticalStance
                || selfDestructChanged
                || ship.Pilot.CorpId != previous.Pilot.CorpId
                || ship.Pilot.AllianceId != previous.Pilot.AllianceId
                || ship.Pilot.WarFaction != previous.Pilot.WarFaction
                || !(ship.Compression ?? []).SequenceEqual(previous.Compression ?? [])
                || ship.Pilot.ShipGroupId == (int)HullClass.StrategicCruiser && !(ship.Modules ?? []).SequenceEqual(previous.Modules ?? [])
            )
            {
                update(new DestinyCommand.OnSlimItemChange(ship.Pilot.ShipId, new ShipSlimItem(ship)));
            }
            if (
                ship.Health is { } currentHealth
                && previous.Health is { } previousHealth
                && (
                    currentHealth.Remaining.Armor != previousHealth.Remaining.Armor
                    || currentHealth.Remaining.Structure != previousHealth.Remaining.Structure
                    || currentHealth.Remaining.Shield != previousHealth.Remaining.Shield
                )
            )
            {
                NotifyHealth(currentHealth);
            }
            long after = _peerOrderSequences.GetValueOrDefault(ship.Pilot.ShipId);
            var orders = space.ReadOrders(ship.Pilot.ShipId);
            long latest = orders.Sequence;
            bool missing = orders.MissingOrders(after) || ship.Stamp - previous.Stamp > SharedSpace.MovementHistoryTicks;
            bool changedWarp = ship.Warp != previous.Warp;
            bool changedAlignment = ship.AlignTo != previous.AlignTo;
            bool reconcileMotion =
                missing
                || orders.Restarted(after)
                || changedWarp
                // An observer that missed the whole warp still needs the current pose and course.
                || after < latest
                    && orders.Orders.Any(order =>
                        order.Sequence > after
                        && (order.WarpExit || changedAlignment && order.Update.Command is DestinyCommand.SetBallPosition)
                    );
            bool refreshCourse = reconcileMotion || changedAlignment;
            if (refreshCourse && ship.Warp is not null)
            {
                // Native AddBalls resynchronizes the existing ball with the authoritative warp stamp.
                update(new DestinyCommand.AddBalls(Ballpark.AddShip(ship, context.SimulatedStamp)));
            }
            else if (refreshCourse)
            {
                if (reconcileMotion)
                {
                    CorrectPosition(ship.Pilot.ShipId, ship.Pilot.Position!, ship.Velocity, ship.Stamp);
                }
                ApplyCourse(context, ship.ForObserver());
            }
            if (!missing && after < latest)
            {
                foreach (var order in orders.Orders)
                {
                    if (order.Sequence <= after)
                    {
                        continue;
                    }
                    bool replay = order.Update.Command switch
                    {
                        DestinyCommand.WarpTo => false,
                        DestinyCommand.CommandBurstVisual visual => visual.Id == context.Pilot.ShipId
                            || current.Any(peer => peer.Pilot.ShipId == visual.Id),
                        DestinyCommand.MicroJumpVisual => true,
                        _ => !refreshCourse,
                    };
                    if (replay)
                    {
                        send(order.Update);
                    }
                }
            }
            _peerOrderSequences[ship.Pilot.ShipId] = latest;
            if (changedWarp)
            {
                effects.WarpEffect(ship.Pilot.ShipId, ship.Warp is not null);
            }
        }
        _peers = current;
        PruneCloakedPeers(context.Pilot.SystemId);
    }

    private void PruneCloakedPeers(int system)
    {
        if (_cloakedPeers.Count != 0)
        {
            // A cloak can end beyond the observer's grid. Keep its marker while
            // the hull still belongs to this system's published scene.
            _cloakedPeers.RemoveWhere(ship => !space.HasPublishedShip(system, ship));
        }
    }

    private long ExpiredGateArrival => _latestGateObservation - GateArrivalWindow;

    // Departure remains eligible at its final tick.
    private long ExpiredGateDeparture => _latestGateObservation - GateDepartureWindow - 1;

    private void PruneGateEvents(int system, long now)
    {
        // A backward wall-clock adjustment must not replay events whose windows closed.
        _latestGateObservation = Math.Max(_latestGateObservation, now);
        Prune(_gateArrivals, ExpiredGateArrival);
        Prune(_gateDepartures, ExpiredGateDeparture);

        void Prune(Dictionary<long, long> events, long expired)
        {
            foreach (var (ship, at) in events)
            {
                if (at <= expired || at > _latestGateObservation && !space.HasPublishedShip(system, ship))
                {
                    events.Remove(ship);
                }
            }
        }
    }

    private bool RememberGateEvent(Dictionary<long, long> events, long ship, long at, long expired, long now)
    {
        if (_observingSince is not long observing || at <= observing || at <= expired || events.GetValueOrDefault(ship) >= at)
        {
            return false;
        }
        events[ship] = at;
        return at <= now;
    }

    private void ObserveGateArrival(ShipContact ship, long now)
    {
        if (
            ship.GateArrival is { } arrival
            && RememberGateEvent(_gateArrivals, ship.Pilot.ShipId, arrival.OccurredAt, ExpiredGateArrival, now)
            && Objects.Any(body => body.Id == arrival.GateId && body.DestinationGateId is not null)
        )
        {
            effects.GateActivity(arrival.GateId, arriving: true);
        }
    }

    private void ObserveGateDeparture(ShipContact ship, long now)
    {
        if (
            ship.DepartureGate is not long departure
            || ship.DepartureAt is not long departed
            || !RememberGateEvent(_gateDepartures, ship.Pilot.ShipId, departed, ExpiredGateDeparture, now)
        )
        {
            return;
        }
        int duration = FlightTravel.JumpDurationTicks * 1000;
        if (ship.ShipcasterDestination is int destination)
        {
            update(new DestinyCommand.JumpOut(ship.Pilot.ShipId, departure, destination, duration, Shipcaster: true));
        }
        else if (Objects.FirstOrDefault(body => body.Id == departure)?.DestinationSystemId is int systemId)
        {
            effects.DepartureEffect(ship.Pilot.ShipId, departure, systemId, duration);
        }
    }
}
