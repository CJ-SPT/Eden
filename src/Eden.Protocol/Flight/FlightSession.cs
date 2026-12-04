using Eden.Gameplay.Agents;
using Eden.Gameplay.Bookmarks;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Loot;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Tournaments;
using Eden.Protocol.Agents;
using Eden.Protocol.Combat;
using Eden.Protocol.Docking;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Targeting;

namespace Eden.Protocol.Flight;

internal sealed partial class FlightSession(
    IShipPositionStore world,
    DockedPilot pilot,
    TimeProvider clock,
    SharedSpace space,
    IReadOnlyList<StaticSpaceObject> objects,
    FittedSpaceModule[]? modules = null,
    IStationDocking? docking = null,
    IPilotHealth? health = null,
    INpcEncounters? encounters = null,
    IWrecks? wrecks = null,
    IPilotMissiles? missiles = null,
    IPilotTackle? tackle = null,
    IPilotShipAppearance? appearance = null,
    IPilotDrones? drones = null,
    IPilotCrimewatch? crimewatch = null,
    IPilotElectronicWarfare? electronicWarfare = null,
    IPilotGateTravel? gates = null,
    IHumanPresence? presence = null,
    IHumanPresenceLease? humanPresenceLease = null,
    ICapsuleerPresentation? presentation = null,
    IPilotMissions? missions = null,
    IPilotCommandBursts? commandBursts = null,
    IDedComplexTravel? dedComplexes = null,
    ICooperativeFleets? fleets = null,
    IPilotWarpDrive? warpDrive = null,
    IPilotInterdiction? interdiction = null,
    Eden.Gameplay.Sovereignty.IPilotEntosis? entosis = null,
    IMilitiaComplexes? complexes = null,
    IPilotCapitalTravel? capital = null,
    Eden.Gameplay.Structures.IPilotTethering? tethering = null,
    IPilotSpaceBoarding? spaceBoarding = null,
    IPilotProbeScanning? probes = null,
    IWarzoneShipcasters? shipcasters = null,
    IEncounterSurveillance? ess = null,
    IResourceWarsExpeditions? resourceWars = null,
    IHostedTournaments? tournaments = null,
    Eden.Gameplay.Structures.IStarbaseShields? starbaseShields = null,
    IAnalysisBeacons? analysisBeacons = null,
    ISkyhookRaidNavigation? skyhookRaids = null
) : IDisposable
{
    private readonly IWarzoneShipcasters? _shipcasters = shipcasters;
    private long _shieldHarmonic = -1;
    private (long ShipId, long? AllianceId, ShipEmblemAppearance Appearance)? _emblems;
    private readonly IPilotCapitalTravel? capitalTravel = capital;
    internal const int ArrivalDurationTicks = FlightTravel.ArrivalDurationTicks;
    internal const int JumpDurationTicks = FlightTravel.JumpDurationTicks;
    internal const int TranslocationDurationTicks = FlightTravel.TranslocationDurationTicks;

    private static long s_lastConnectionId;
    private readonly long _connectionId = Interlocked.Increment(ref s_lastConnectionId);
    internal long ConnectionIdentity => _connectionId;

    private FlightEffects? _effects;
    private FlightScene? _scene;
    private FlightModuleEffects? _moduleEffects;
    private Eden.Gameplay.Structures.PilotTether? _tether;
    private long? _resourceWarsArrival;

    internal ResourceWarsPilot ResourceWarsPilot =>
        new(
            Pilot.PilotId,
            Pilot.ShipId,
            _connectionId,
            Pilot.SystemId,
            Pilot.Position,
            Pilot.Flight.ShipRadius,
            CanTarget && !PreparingWarp && !MissionGateRules.DefaultRestricted(Pilot.ShipGroupId)
        );

    internal long? TakeResourceWarsArrival()
    {
        if (!CanTarget || PreparingWarp)
        {
            return null;
        }
        var arrival = _resourceWarsArrival;
        _resourceWarsArrival = null;
        return arrival;
    }

    private void RefreshTether()
    {
        if (tethering?.Available != true)
        {
            return;
        }
        var next = tethering.Advance(
            Pilot.PilotId,
            new(
                CanUseSelfModules && SelfDestructTime is null,
                InWarp || PreparingWarp,
                Cloaked,
                ModuleEffects.WarpBlocked,
                BastionActive || SubcapitalFieldSpooling
            )
        );
        Effects.Tether(Pilot.ShipId, next, _tether);
        _tether = next;
    }

    private void ReleaseTether()
    {
        if (tethering is not null)
        {
            tethering.Release(Pilot.PilotId);
            Effects.Tether(Pilot.ShipId, null, _tether);
            _tether = null;
        }
    }

    private readonly IHumanPresenceLease? _humanPresence = humanPresenceLease ?? presence?.Select(pilot.PilotId, pilot.SystemId);

    // Docking can replace Pilot before the lazy effect state is first needed.
    private readonly FlightProperties _initialFlight = pilot.Flight;
    private NavigationState _navigation = new();
    private ShipDirtState? _dirt;
    private bool _disconnecting;
    private bool _safeLogoffCompleted;
    private bool _destroying;
    private bool _accelerationGateWarp;
    private readonly List<InventoryChange> _gateInventoryChanges = [];

    internal IReadOnlyList<InventoryChange> TakeGateInventoryChanges()
    {
        var items = _gateInventoryChanges.ToArray();
        _gateInventoryChanges.Clear();
        return items;
    }

    private int _simulatedStamp = space.Stamp(clock);
    private readonly FlightTravel _travel = new();

    private FlightEffects Effects => _effects ??= new(Update);
    private FlightScene Scene =>
        _scene ??= new(
            space,
            clock,
            objects,
            Effects,
            Update,
            Updates.Add,
            health,
            encounters,
            wrecks,
            missiles,
            drones,
            commandBursts,
            fleets,
            NotificationsBeforeFlight.Add,
            spaceBoarding
        );
    private FlightSceneContext SceneContext =>
        new(Pilot, InBallpark || Pilot.InStructure, CanTarget, _simulatedStamp, _structureObserver, _shieldHarmonic, _skyhookRaidLinkUntil);
    private long? _controlledStructureId;
    private StaticSpaceObject? _structureObserver;

    internal void SetStructureControl(long? structureId)
    {
        if (_controlledStructureId.HasValue && structureId is null)
        {
            Updates.Clear();
        }
        _controlledStructureId = structureId;
        _structureObserver = structureId is long id ? Scene.Objects.FirstOrDefault(body => body.Id == id) : null;
    }

    private FlightModuleEffects ModuleEffects => _moduleEffects ??= new(_initialFlight, modules, Effects);
    private int Stamp => space.Stamp(clock);

    public bool InBallpark { get; private set; }
    internal int CurrentStamp => Stamp;
    internal int SimulatedStamp => _simulatedStamp;

    public bool Translocating => _travel.Translocating;
    private bool SourceSceneLocked =>
        _travel.Gate is { Destination.Wormhole: null }
        || _travel.Translocation is { } transfer && (!transfer.AwaitingSourceState || transfer.PublishedSourceStamp is not null);

    private DockedPilot _pilot = pilot;
    public DockedPilot Pilot
    {
        get => _pilot;
        private set
        {
            if (value.SystemId != _pilot.SystemId)
            {
                _humanPresence?.Transfer(value.SystemId);
                presentation?.Refresh();
            }
            _pilot = value with { Identity = value.Identity with { Fleet = _pilot.Identity.Fleet } };
        }
    }

    internal void RenameShip(string name) => Pilot = Pilot with { Ship = Pilot.Ship with { Name = name } };

    internal bool ChangeCapsuleType(Eden.Gameplay.Characters.CapsuleTypeChange capsule)
    {
        if (Pilot.ShipId != capsule.ShipId || Pilot.ShipGroupId != FleetDefinitions.CapsuleGroup)
        {
            return false;
        }
        Pilot = Pilot with { Ship = Pilot.Ship with { TypeId = capsule.TypeId, Name = capsule.Name } };
        if (InBallpark && !_destroying)
        {
            var contact = CreateContact();
            Update(new DestinyCommand.OnSlimItemChange(Pilot.ShipId, new ShipSlimItem(contact)));
            space.Publish(contact);
        }
        return true;
    }

    internal void UpdateGender(int gender) =>
        Pilot = Pilot with { Identity = Pilot.Identity with { Profile = Pilot.Profile with { GenderId = gender } } };

    public List<StampedDestinyUpdate> Updates { get; } = [];
    internal List<PilotNotification> NotificationsBeforeFlight { get; } = [];
    public bool Moving => _navigation.Direction is not null || _navigation.Warp is not null || _navigation.Velocity != SpacePosition.Zero;
    internal SpatialStatus SpatialStatus => space.SpatialStatus(Pilot.ShipId);
    internal bool ModuleCloaked => SpatialStatus.CloakModuleId != 0;
    internal bool GateCloaked => SpatialStatus.GateCloaked(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
    public bool Cloaked => ModuleCloaked || GateCloaked;
    public SpacePosition Heading => _navigation.Direction ?? _navigation.LastHeading;

    internal SpacePosition HeadingOf(long shipId) =>
        shipId == Pilot.ShipId ? Heading : space.MotionHeading(Pilot.SystemId, shipId) ?? SpacePosition.Zero;

    private SpatialActivation? _microJump;
    public bool MicroJumpSpooling => _microJump is not null;
    public bool CanTarget =>
        !Cloaked
        && InBallpark
        && !_destroying
        && Pilot.Position is not null
        && _travel.Gate is null
        && !Translocating
        && _navigation.Warp is null;
    internal bool CanAcquireTargets => CanTarget && SpatialStatus.TargetingReadyAt <= clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    internal bool TournamentRestricts(TournamentRestrictions rule) =>
        ((tournaments?.Restrictions(Pilot.SystemId, Pilot.PilotId) ?? TournamentRestrictions.None) & rule) != 0;

    public bool InWarp => _navigation.Warp is not null;
    private bool _wormholeJumpCancelled;

    internal bool ConsumeWormholeJumpCancellation()
    {
        bool cancelled = _wormholeJumpCancelled;
        _wormholeJumpCancelled = false;
        return cancelled;
    }

    internal bool PreparingWarp => _navigation.WarpDestination is not null;
    internal long PilotNavigationRevision { get; private set; }

    internal StaticSpaceObject? LocalStation(long id) =>
        Scene.Objects.FirstOrDefault(body => body.Id == id && body.CategoryId == (int)InventoryCategory.Station);

    internal StaticSpaceObject? LocalObject(long id) => Scene.Objects.FirstOrDefault(body => body.Id == id);

    internal bool NearEnoughToDock(StaticSpaceObject station) =>
        Pilot.Position is { } position
        && position.DistanceTo(station.Position) <= station.Radius + Pilot.Flight.ShipRadius + DockingDefinitions.MaximumRange;

    public bool MicrowarpdriveBlocked => ModuleEffects.MwdBlocked;

    // Pinned shieldBoosting effect 4 is warp-safe. Gate/session transitions and
    // the terminal hull transition still prevent local module activations.
    public bool CanUseSelfModules => InBallpark && !_destroying && Pilot.Position is not null && _travel.Gate is null && !Translocating;
    public SpacePosition Velocity => _navigation.Velocity;
    public float BaseSpeed => ModuleEffects.BaseFlight.MaxSpeed;

    internal IReadOnlyList<DroneContact> VisibleDrones => Scene.VisibleDrones;
    public IReadOnlyList<NpcContact> VisibleNpcs => Scene.VisibleNpcs;
    public IReadOnlyList<WreckContact> VisibleWrecks => Scene.VisibleWrecks;
    public IReadOnlyList<MissileContact> VisibleMissiles => Scene.VisibleMissiles;

    internal CommandBurstCandidate[] CommandBurstCandidates() => space.CommandBurstCandidates(Pilot);

    internal void NotifyCommandBursts(IReadOnlyList<CommandBurstBoost> boosts) =>
        Update(
            new DestinyCommand.DbuffUpdated(
                Pilot.ShipId,
                SkyhookShipLinkRules.AppendEffects(boosts, _skyhookRaidLinkUntil, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
            )
        );

    internal void NotifyCommandBurstPulse(CommandBurstModule module, IReadOnlyList<long> recipients, int? charge)
    {
        string family = module.Effect switch
        {
            DogmaEffect.ArmorCommandBurst => "Armor",
            DogmaEffect.ShieldCommandBurst => "Shield",
            DogmaEffect.SkirmishCommandBurst => "Skirmish",
            DogmaEffect.MiningForemanBurst => "Mining",
            _ => "Information",
        };
        Emit(
            Pilot.ShipId,
            null,
            "effects.WarfareLinkSphere" + family,
            new() { ["graphicRadius"] = module.Radius, ["radius"] = module.Radius }
        );
        foreach (long recipient in recipients)
        {
            Emit(recipient, Pilot.ShipId, "effects.WarfareLink" + family, null);
        }

        void Emit(long ship, long? target, string graphic, Dictionary<string, object?>? info)
        {
            var command = new DestinyCommand.CommandBurstVisual(ship, module.Id, module.TypeId, target, charge, graphic, info);
            // Publish the source and recipient visuals together in the emitting ship's flight stream.
            Update(command);
        }
    }

    internal SmartbombCandidates SmartbombCandidates()
    {
        Scene.RefreshNpcs(SceneContext);
        Scene.RefreshDrones(SceneContext);
        Scene.RefreshMissiles(SceneContext);
        return new(
            space.SmartbombShips(Pilot),
            VisibleNpcs.Where(npc => npc.Warp is null).Select(npc => npc.Id).ToArray(),
            VisibleDrones.Where(drone => drone.RecallWarp is null).Select(drone => drone.Id).ToArray(),
            VisibleMissiles.Select(missile => missile.Id).ToArray(),
            Scene.Objects
        );
    }

    internal AdvancedWeaponCycle VortonCandidates()
    {
        Scene.RefreshNpcs(SceneContext);
        Scene.RefreshDrones(SceneContext);
        return new(
            WeaponActivation.Vorton,
            Ships: space.SmartbombShips(Pilot, includeCloaked: false),
            Npcs: VisibleNpcs.Where(npc => npc.Warp is null).Select(npc => npc.Id).ToArray(),
            Drones: VisibleDrones.Where(drone => drone.RecallWarp is null).Select(drone => drone.Id).ToArray()
        );
    }

    public void RefreshDrones() => Scene.RefreshDrones(SceneContext);

    private void PublishContact()
    {
        RefreshTether();
        if (InBallpark && !_destroying)
        {
            space.Publish(CreateContact());
        }
    }

    private long? DirtTimestamp()
    {
        if (appearance is not null && _dirt?.ShipId != Pilot.ShipId)
        {
            _dirt = appearance.Read(Pilot.PilotId, Pilot.ShipId);
        }
        return _dirt?.Timestamp;
    }

    public void UpdateFleet(FleetIdentity? identity)
    {
        _pilot = Pilot with { Identity = Pilot.Identity with { Fleet = identity } };
    }

    public void UpdateCorporation(CorporationIdentity identity)
    {
        Pilot = Pilot with
        {
            Identity = Pilot.Identity with
            {
                CorporationId = identity.Id,
                CorporationTicker = identity.Ticker,
                CorporationRoles = identity.Roles,
                CorporationAccess = identity.Access,
                CorporationAccountKey = identity.AccountKey,
                AllianceId = identity.AllianceId,
                WarFaction = identity.WarFaction,
            },
        };
        if (InBallpark && !_destroying)
        {
            var contact = CreateContact();
            Update(new DestinyCommand.OnSlimItemChange(Pilot.ShipId, new ShipSlimItem(contact)));
            space.Publish(contact);
        }
    }

    public void RefreshDirtTimestamp(long shipId, long timestamp)
    {
        if (Pilot.ShipId != shipId)
        {
            return;
        }
        _dirt = new(shipId, timestamp);
        if (InBallpark && !_destroying)
        {
            var contact = CreateContact();
            Update(new DestinyCommand.OnSlimItemChange(shipId, new ShipSlimItem(contact)));
            space.Publish(contact);
        }
    }

    internal IReadOnlyList<StaticSpaceObject> VisibleAsteroids => Scene.VisibleAsteroids;

    internal StaticSpaceObject? FindBookmarkObject(long id) => Scene.NavigationTarget(SceneContext, id);

    public TargetContact? FindTarget(long id) => Scene.FindTarget(SceneContext, id);

    internal void RefreshStructureObservers()
    {
        if (_controlledStructureId is not null)
        {
            _simulatedStamp = Stamp;
            Scene.RefreshPeers(SceneContext);
            RefreshNpcs();
            RefreshDrones();
        }
    }

    internal bool HasPeerShip(long id) => id != Pilot.ShipId && space.FindArea(Pilot.SystemId, id) is not null;

    internal PilotWeaponTarget? FindPilotWeaponTarget(long id) => Scene.FindPilotWeaponTarget(SceneContext, id);

    internal bool NpcInWarp(long id) => Scene.NpcInWarp(id);

    public void RefreshMissiles() => Scene.RefreshMissiles(SceneContext);

    internal int MoonSurveyCount => Scene.MoonSurveyCount;

    internal void AddMoonSurveyProbe(MoonSurveyLaunch survey) => Scene.AddMoonSurveyProbe(Pilot, survey);

    internal MoonSurveyLaunch[] TakeCompletedMoonSurveys(long now) =>
        InBallpark && Pilot.Position is not null ? Scene.TakeCompletedMoonSurveys(now) : [];

    private StaticSpaceObject? NavigationTarget(long id) => Scene.NavigationTarget(SceneContext, id);

    // Global celestials and fixed agents use the bookmark surface range, which can exceed local target tracking range.
    private StaticSpaceObject? ApproachTarget(long id) => Scene.FixedApproachTarget(id) ?? NavigationTarget(id);

    public void RefreshWrecks() => Scene.RefreshWrecks(SceneContext);

    internal void AddWreck(Eden.Gameplay.Loot.WreckContact contact) => Scene.AddWreck(SceneContext, contact);

    public void RefreshNpcs() => Scene.RefreshNpcs(SceneContext);

    public void NotifyNpcWeapon(long npcId, NpcWeaponContact weapon) => Scene.NotifyNpcWeapon(npcId, weapon);

    public void BeginShipLoss()
    {
        starbaseShields?.ClearShipPassword(Pilot.PilotId, Pilot.ShipId);
        ClearSelfDestruct();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        tackle?.Cancel(Pilot.PilotId, Pilot.ShipId);
        electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        _destroying = true;
        space.Leave(Pilot.ShipId);
    }

    public void ReplaceDestroyedShip(
        DockedPilot replacement,
        IReadOnlyList<StaticSpaceObject>? destination = null,
        IReadOnlyList<InventoryItem>? items = null
    )
    {
        long destroyed = Pilot.ShipId;
        Scene.StopNpcWeapons(destroyed);
        Pilot = replacement;
        ModuleEffects.AdoptHull(replacement.Flight, items ?? []);
        _navigation.AdoptHull();
        Scene.ForgetMissiles();
        _destroying = false;
        if (replacement.Position is null)
        {
            // A dead pod has no replacement ego in this ballpark. The session
            // delta loads the home station after the old pod's terminal removal.
            Update(new DestinyCommand.RemoveBall(destroyed, true));
            InBallpark = false;
            Scene.LeaveSpace();
            Scene.ReplaceObjects(destination ?? throw new InvalidOperationException("The respawn system is missing."));
            _navigation.Dock();
            _travel.Reset();
            return;
        }
        // Load the new ego before removing the old hull so the client can adopt it during the session change.
        var contact = CreateContact();
        Update(new DestinyCommand.AddBalls(Ballpark.AddShip(contact, Stamp)));
        Update(new DestinyCommand.RemoveBall(destroyed, true));
        space.Publish(contact);
    }

    public void NotifyHealth(ShipHealth current) => Scene.NotifyHealth(current);

    internal void RefreshAnomalies(IReadOnlyList<StaticSpaceObject> objects) => Scene.RefreshAnomalies(SceneContext, objects);

    public void RefreshAsteroids(IReadOnlyList<StaticSpaceObject> asteroids) => Scene.RefreshAsteroids(SceneContext, asteroids);

    internal void RefreshStructures(IReadOnlyList<StaticSpaceObject> structures)
    {
        if (_controlledStructureId is long id)
        {
            _structureObserver = structures.FirstOrDefault(body => body.Id == id);
        }
        Scene.RefreshStructures(SceneContext, structures);
    }

    internal void RefreshAbyssal(IReadOnlyList<StaticSpaceObject> contacts) => Scene.RefreshAbyssal(SceneContext, contacts);

    internal void RefreshAbyssalPlaytest(IReadOnlyList<StaticSpaceObject> contacts) =>
        Scene.RefreshAbyssal(SceneContext, contacts, playtest: true);

    private void RefreshVisibleAsteroids() => Scene.RefreshVisibleAsteroids(SceneContext);

    private ShipMotion Motion() =>
        new(
            Pilot.ShipId,
            Pilot.SystemId,
            _simulatedStamp,
            Pilot.Position!,
            Pilot.Flight,
            _navigation,
            _travel.Gate is null && !_destroying && !Cloaked,
            _navigation.FollowTarget is { } target ? ApproachTarget(target.Id) : null,
            _shieldHarmonic
        );

    private void PublishMotion()
    {
        if (Pilot.Position is not null && world is ISystemMotionStore)
        {
            space.PublishMotion(Motion());
        }
    }

    public void Checkpoint()
    {
        if (_safeLogoffCompleted)
        {
            return;
        }
        using (space.UseSystem(Pilot.SystemId))
        {
            if (space.HasPassengerArrival(Pilot.ShipId))
            {
                return;
            }
            if (space.ConsumeDisplacement(Pilot.ShipId) is { } displacement)
            {
                var destination = displacement.Position;
                Pilot = Pilot with { Position = destination };
                _navigation = displacement.PriorNavigation?.Copy() ?? new();
                _simulatedStamp = displacement.Stamp;
                CorrectPosition(Pilot.ShipId, destination, _navigation.Velocity, _simulatedStamp);
                if (displacement.PriorNavigation is null)
                {
                    Updates.Add(new(_simulatedStamp, new DestinyCommand.Stop(Pilot.ShipId)));
                }
                if (displacement.Landing is { } landing)
                {
                    Updates.Add(new(_simulatedStamp, landing));
                }
                PublishMotion();
                PublishContact();
            }
            SynchronizeGateCloak();
            ExpireUndockProtection();
            RefreshSkyhookRaidLink();
            RefreshTackle();
            RefreshInterdiction();
            RefreshTether();
            int now = Stamp;
            if (Pilot.Position is not null && world is ISystemMotionStore motionStore)
            {
                var history = space.Advance(Motion(), now, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(), motionStore, Scene.Objects);
                bool recover = history.Count > 0 && history[0].Ship.Stamp > _simulatedStamp + 1;
                if (recover)
                {
                    history = [history[^1]];
                }
                foreach (var result in history)
                {
                    _simulatedStamp = result.Ship.Stamp;
                    _navigation = result.Ship.Navigation.Copy();
                    Pilot = Pilot with { Position = result.Ship.Position };
                    ApplyChanges(result.Changes, shared: true);
                    if (_shieldHarmonic != result.Ship.ShieldHarmonic)
                    {
                        _shieldHarmonic = result.Ship.ShieldHarmonic;
                        Update(
                            new DestinyCommand.SetBallHarmonic(Pilot.ShipId, _shieldHarmonic, Pilot.CorpId, Pilot.Identity.AllianceId ?? -1)
                        );
                    }
                    if (result.ShieldCorrected)
                    {
                        CorrectPosition(Pilot.ShipId, result.Ship.Position, _navigation.Velocity, _simulatedStamp);
                    }
                }
                _simulatedStamp = now;
                ApplyTournamentNavigationRestrictions();
                RefreshTether();
                if (recover && InBallpark)
                {
                    var contact = CreateContact();
                    if (_navigation.Warp is not null)
                    {
                        Snapshot(space.Peers(Pilot), contact);
                    }
                    else
                    {
                        CorrectPosition(Pilot.ShipId, Pilot.Position!, _navigation.Velocity, now);
                        ApplyCourse(contact);
                    }
                }
                return;
            }
            var previous = Pilot.Position;
            while (_simulatedStamp < now && Moving && Pilot.Position is { } position)
            {
                _simulatedStamp++;
                Evolve(position);
            }
            _simulatedStamp = now;
            ApplyTournamentNavigationRestrictions();
            if (Pilot.Position != previous)
            {
                world.SetPosition(Pilot.ShipId, Pilot.Position);
            }
            RefreshTether();
        }
    }

    private void ApplyTournamentNavigationRestrictions()
    {
        if (Pilot.Position is null || _navigation.Warp is not null || _travel.Gate is not null || Translocating)
        {
            return;
        }
        if (_navigation.WarpDestination is not null)
        {
            if (!TournamentRestricts(TournamentRestrictions.Warp))
            {
                return;
            }
            _navigation.CancelAlignment();
            WarpEffect(Pilot.ShipId, false);
        }
        else if (_navigation.SpeedFraction <= 0 || !TournamentRestricts(TournamentRestrictions.Movement))
        {
            return;
        }
        _navigation.Stop();
        Update(new DestinyCommand.Stop(Pilot.ShipId));
        PublishMotion();
        PublishContact();
    }

    internal IDisposable? UseSystem() => space.UseSystem(Pilot.SystemId);

    private void CorrectPosition(long id, SpacePosition position, SpacePosition velocity, int stamp) =>
        Scene.CorrectPosition(id, position, velocity, stamp);

    public void RefreshTackle(bool force = false)
    {
        if (tackle is null || !InBallpark || Pilot.Position is null || _destroying)
        {
            return;
        }
        if (
            !ModuleEffects.RefreshTackle(
                tackle,
                Pilot,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                force,
                _navigation.WarpDestination is not null
            )
        )
        {
            return;
        }
        ApplyFlightProperties();
        bool blocked = ModuleEffects.WarpBlocked || _accelerationGateWarp && ModuleEffects.IncomingTackle.Any(t => t.Module.Strength > 0);
        if (blocked && _navigation.WarpDestination is not null)
        {
            _navigation.CancelAlignment();
            _navigation.Stop();
            WarpEffect(Pilot.ShipId, false);
            Update(new DestinyCommand.Stop(Pilot.ShipId));
        }
    }

    internal void RefreshInterdiction()
    {
        if (interdiction is null || !InBallpark || Pilot.Position is null)
        {
            return;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        Scene.RefreshInterdiction(
            SceneContext,
            interdiction
                .Contacts(Pilot.SystemId, now)
                .Where(contact => Pilot.Position.DistanceTo(contact.Position) <= NpcEncounterDefinitions.VisibilityRange)
                .ToArray()
        );
        if (
            _navigation.Warp is null
            && _navigation.WarpDestination is { } destination
            && interdiction.Resolve(Pilot.ShipId, Pilot.SystemId, Pilot.Position, destination, now).Blocked
        )
        {
            _navigation.CancelAlignment();
            _navigation.Stop();
            WarpEffect(Pilot.ShipId, false);
            Update(new DestinyCommand.Stop(Pilot.ShipId));
        }
    }

    private void Evolve(SpacePosition position)
    {
        var tick = _navigation.Advance(
            Pilot.ShipId,
            _simulatedStamp,
            Pilot.Flight,
            position,
            ApproachTarget,
            Scene.Objects.Where(o => o.GroupId != AsteroidDefinitions.BeltGroup).ToArray()
        );
        Pilot = Pilot with { Position = tick.Position };
        ApplyChanges(tick.Changes);
    }

    private void ApplyChanges(IReadOnlyList<NavigationChange> changes, bool shared = false)
    {
        void Send(DestinyCommand command, int? sourceStamp = null)
        {
            int stamp = sourceStamp ?? _simulatedStamp;
            Updates.Add(new(stamp, command));
            if (!shared)
            {
                space.RecordOrder(Pilot.ShipId, new(stamp, command));
            }
        }
        foreach (var change in changes)
        {
            switch (change)
            {
                case NavigationChange.WarpExited:
                    if (!shared)
                    {
                        space.RecordWarpExit(Pilot.ShipId, _simulatedStamp);
                    }
                    WarpEffect(Pilot.ShipId, false);
                    break;
                case NavigationChange.Heading heading:
                    Send(
                        new DestinyCommand.GotoDirection(Pilot.ShipId, heading.Direction.X, heading.Direction.Y, heading.Direction.Z),
                        _simulatedStamp - 1
                    );
                    break;
                case NavigationChange.Stopped:
                    Send(new DestinyCommand.Stop(Pilot.ShipId), _simulatedStamp - 1);
                    break;
            }
        }
    }

    private ShipContact CreateContact() =>
        new(
            PilotContact.From(Pilot),
            _navigation.Velocity,
            _navigation.Direction,
            _navigation.SpeedFraction,
            _navigation.FollowTarget is null ? null : _navigation.FollowRange,
            _navigation.Warp,
            _navigation.WarpDestination,
            _navigation.AlignStamp,
            (int)Math.Round(Pilot.Flight.WarpSpeed * 1000),
            _navigation.FollowTarget?.Id ?? 0,
            _travel.Gate?.Destination.SourceId,
            _travel.IsArriving(Stamp) && (SpatialStatus.GateCloakUntil == 0 || GateCloaked),
            ModuleEffects.Modules,
            ModuleEffects.Mining,
            health?.Read(Pilot.PilotId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()),
            ModuleEffects.Weapons,
            ModuleEffects.ShieldBoosts,
            ModuleEffects.Propulsion,
            _navigation.FollowMode,
            ModuleEffects.LocalRepairs,
            ModuleEffects.Hardeners,
            ModuleEffects.Support,
            ModuleEffects.TackleEffects,
            _simulatedStamp,
            DirtTime: DirtTimestamp(),
            ElectronicWarfare: ModuleEffects.ElectronicWarfare,
            RemoteRepairs: ModuleEffects.RemoteRepairs,
            CapacitorEffects: ModuleEffects.CapacitorEffects,
            SignatureSuppressions: ModuleEffects.SignatureSuppressions,
            AssaultDamageControls: ModuleEffects.AssaultDamageControls,
            GateArrival: _travel.Arrival,
            DepartureAt: _travel.DepartureAt,
            Cloaked: Cloaked,
            MicroJump: _microJump,
            GateCloakUntil: GateCloaked ? SpatialStatus.GateCloakUntil : 0,
            ConnectionId: _connectionId,
            Tether: _tether,
            Compression: _compressionFacilities,
            DestinationPoint: _navigation.DestinationPoint,
            SelfDestructTime: SelfDestructTime,
            ShipcasterDestination: _travel.Gate?.Destination is { Shipcaster: not null } departure ? departure.System.Id : null,
            UndockProtectionUntil: _undockProtectionUntil,
            TacticalStance: Pilot.Ship.TacticalStance,
            Emblems: Emblems(),
            ShieldHarmonic: _shieldHarmonic
        );

    private ShipEmblemAppearance Emblems()
    {
        if (_emblems is { } previous && previous.ShipId == Pilot.ShipId && previous.AllianceId == Pilot.Identity.AllianceId)
        {
            return previous.Appearance;
        }
        var appearance = space.ReadEmblems(Pilot.PilotId, Pilot.ShipId);
        _emblems = (Pilot.ShipId, Pilot.Identity.AllianceId, appearance);
        return appearance;
    }

    internal void RefreshEmblems(ShipEmblemFitting fitting)
    {
        if (fitting.ShipId != Pilot.ShipId)
        {
            return;
        }
        var previous = Emblems();
        _emblems = (fitting.ShipId, Pilot.Identity.AllianceId, fitting.Appearance);
        if (previous != fitting.Appearance && InBallpark)
        {
            var contact = CreateContact();
            space.Publish(contact);
            Update(new DestinyCommand.OnSlimItemChange(fitting.ShipId, new ShipSlimItem(contact)));
        }
    }

    public void RefreshFitting(IReadOnlyDictionary<DogmaAttributeId, double> attributes)
    {
        Checkpoint();
        Pilot = ModuleEffects.RefreshFitting(Pilot, attributes);
        ApplyFlightProperties();
    }

    public void SetBaseSpeed(double speed)
    {
        if (!double.IsFinite(speed) || speed <= 0 || speed > float.MaxValue)
        {
            throw new InvalidDataException("Invalid ship navigation speed.");
        }
        Checkpoint();
        ModuleEffects.SetBaseSpeed(speed);
        ApplyFlightProperties();
    }

    public void SetPropulsionEffect(PropulsionContact? effect)
    {
        Checkpoint();
        var change = ModuleEffects.SetPropulsion(effect);
        ApplyFlightProperties();
        ModuleEffects.ReplayPropulsion(Pilot.ShipId, change);
        PublishContact();
    }

    private void ApplyFlightProperties()
    {
        var properties = ModuleEffects.Flight;
        if (entosis?.SpeedLimit(Pilot.ShipId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()) is double limit)
        {
            properties = properties with { MaxSpeed = (float)Math.Min(properties.MaxSpeed, limit) };
        }
        if (SkyhookRaidLinkActive)
        {
            properties = properties with { MaxSpeed = Math.Min(properties.MaxSpeed, SkyhookShipLinkRules.MaximumSpeed) };
        }
        if (Pilot.Flight == properties)
        {
            return;
        }
        Pilot = Pilot with { Flight = properties };
        PublishMotion();
        if (InBallpark)
        {
            Update(new DestinyCommand.SetBallMass(Pilot.ShipId, properties.Mass));
            Update(new DestinyCommand.SetMaxSpeed(Pilot.ShipId, (double)properties.MaxSpeed));
            if (!_destroying)
            {
                space.Publish(CreateContact());
            }
        }
    }

    public void SetMiningEffect(MiningContact effect, bool active)
    {
        ModuleEffects.SetMiningEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetElectronicWarfareEffect(ElectronicWarfareSpaceContact effect, bool active)
    {
        ModuleEffects.SetElectronicWarfareEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetTackleEffect(TackleContact effect, bool active)
    {
        ModuleEffects.SetTackleEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void RefreshModules(IReadOnlyList<InventoryItem> items)
    {
        var previous = ModuleEffects.Modules;
        ModuleEffects.RefreshModules(items);
        if (
            InBallpark
            && !_destroying
            && Pilot.ShipGroupId == (int)HullClass.StrategicCruiser
            && !(previous ?? []).SequenceEqual(ModuleEffects.Modules ?? [])
        )
        {
            var contact = CreateContact();
            Update(new DestinyCommand.OnSlimItemChange(Pilot.ShipId, new ShipSlimItem(contact)));
            space.Publish(contact);
        }
    }

    public void SetWeaponEffect(WeaponContact effect, bool active)
    {
        ModuleEffects.SetWeaponEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void RepeatWeaponEffect(WeaponContact previous, WeaponContact current)
    {
        using var phase = Eden.Infrastructure.Diagnostics.SessionPerformance.Phase("weapon.publish");
        ModuleEffects.RepeatWeaponEffect(Pilot.ShipId, previous, current);
        PublishContact();
    }

    public void SetRemoteRepairEffect(RemoteRepairCycle repair, bool active)
    {
        ModuleEffects.SetRemoteRepairEffect(Pilot.ShipId, repair, active);
        PublishContact();
    }

    internal bool SeesStructureEffect(long sourceId, long? targetId) =>
        SceneContext.Position is { } observer
        && LocalObject(sourceId) is { } source
        && observer.DistanceTo(source.Position) <= NpcEncounterDefinitions.VisibilityRange
        && (
            targetId is null
            || targetId == Pilot.ShipId
            || VisiblePeers.Any(p => p.Pilot.ShipId == targetId)
            || VisibleNpcs.Any(n => n.Id == targetId)
        );

    internal void StructureBeamEffect(Eden.Protocol.Structures.StructureBeam beam, bool active) => Effects.StructureBeam(beam, active);

    public void SetCapacitorEffect(CapacitorCycle effect, bool active)
    {
        ModuleEffects.SetCapacitorEffect(effect, active);
        PublishContact();
    }

    public void SetLocalRepairEffect(LocalRepairContact effect, bool active)
    {
        ModuleEffects.SetLocalRepairEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetHardenerEffect(HardenerContact effect, bool active)
    {
        ModuleEffects.SetHardenerEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetSignatureSuppressionEffect(SignatureSuppressionContact effect, bool active)
    {
        ModuleEffects.SetSignatureSuppressionEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetAssaultDamageControlEffect(AssaultDamageControlContact effect, bool active)
    {
        ModuleEffects.SetAssaultDamageControlEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void SetSupportEffect(SupportContact effect, bool active)
    {
        ModuleEffects.SetSupportEffect(Pilot.ShipId, effect, active);
        if (active && SupportModuleDefinitions.DisallowsTethering(effect.Module.Effect))
        {
            ReleaseTether();
        }
        PublishContact();
    }

    internal long? ActivePropulsionModuleId => ModuleEffects.Propulsion?.Module.ItemId;

    internal void RefreshSupportFitting(
        IReadOnlyDictionary<DogmaAttributeId, double> hull,
        IReadOnlyDictionary<DogmaAttributeId, double>? propulsion
    )
    {
        ModuleEffects.RefreshSupportPropulsion(propulsion);
        RefreshFitting(hull);
    }

    public void SetShieldBoostEffect(ShieldBoostContact effect, bool active)
    {
        ModuleEffects.SetShieldBoostEffect(Pilot.ShipId, effect, active);
        PublishContact();
    }

    public void RefreshPeers()
    {
        using var phase = Eden.Infrastructure.Diagnostics.SessionPerformance.Phase("contact.peers");
        using (space.UseSystem(Pilot.SystemId))
        {
            RefreshPeersCore();
            RefreshDrones();
        }
    }

    private void RefreshPeersCore()
    {
        RefreshShipcaster();
        if (_controlledStructureId is not null)
        {
            if (_structureObserver is not null)
            {
                _simulatedStamp = Stamp;
                Scene.RefreshPeers(SceneContext);
            }
            return;
        }
        Checkpoint();
        PublishMotion();
        var contact = CreateContact();
        space.Publish(contact);
        Scene.RefreshPeers(SceneContext);
    }

    internal IReadOnlyList<ShipContact> VisiblePeers => Scene.VisiblePeers;

    internal void NotifyFleetHealth(ShipHealth health) =>
        Updates.Add(new(_simulatedStamp, new DestinyCommand.OnFleetDamageStateChange(health.ShipId, health.DamageState())));

    public IEnumerable<PilotContact> VisiblePilots() => space.Peers(Pilot).Select(ship => ship.Pilot).Prepend(PilotContact.From(Pilot));

    internal long? SightPartition(long shipId) => InBallpark ? space.SightPartition(Pilot, shipId) : null;

    private void LeaveSpace(bool keepBallpark = false, bool keepShieldPassword = false)
    {
        if (!keepShieldPassword)
        {
            starbaseShields?.ClearShipPassword(Pilot.PilotId, Pilot.ShipId);
        }
        _shieldHarmonic = -1;
        EndUndockProtection(publish: false);
        CancelSelfDestruct(publish: false);
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        _accelerationGateWarp = false;
        if (_disconnecting)
        {
            drones?.Disconnect(Pilot.PilotId, Pilot.ShipId);
            tackle?.Disconnect(Pilot.PilotId, Pilot.ShipId);
            electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId);
        }
        else
        {
            drones?.Release(Pilot.PilotId, Pilot.ShipId);
            tackle?.Cancel(Pilot.PilotId, Pilot.ShipId);
            electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        }
        ModuleEffects.ReconcileReleasedTackle(tackle, Pilot.PilotId);
        if (!keepBallpark)
        {
            InBallpark = false;
            Scene.LeaveSpace();
        }
        ModuleEffects.ClearEffects();
        Pilot = Pilot with { Flight = ModuleEffects.BaseFlight };
        if (!_safeLogoffCompleted)
        {
            space.Leave(Pilot.ShipId);
        }
    }

    public void Dispose()
    {
        try
        {
            Checkpoint();
            PrepareDisconnect();
        }
        finally
        {
            try
            {
                _travel.CancelTranslocation();
                LeaveSpace();
            }
            finally
            {
                try
                {
                    _humanPresence?.Dispose();
                }
                finally
                {
                    presentation?.Refresh();
                }
            }
        }
    }

    internal void RetireStoredShip()
    {
        ClearSelfDestruct();
        space.Leave(Pilot.ShipId);
        Pilot = Pilot with { Position = null };
    }

    public void PrepareDisconnect()
    {
        if (_disconnecting)
        {
            return;
        }
        try
        {
            SettleProbeExpiries();
        }
        finally
        {
            if (crimewatch is not null)
            {
                crimewatch.Disconnect(Pilot.PilotId, Pilot.ShipId);
                _disconnecting = true;
            }
        }
    }

    internal bool TryCompleteSafeLogoff(SharedTargetLocks.ActivityWatch targeting, Func<bool> eligible)
    {
        SettleProbeExpiries();
        if (!space.TryCompleteSafeLogoff(Pilot, _connectionId, targeting, eligible))
        {
            return false;
        }
        _safeLogoffCompleted = true;
        _disconnecting = true;
        InBallpark = false;
        return true;
    }

    private void SettleProbeExpiries()
    {
        if (Pilot.Position is not null)
        {
            probes?.SettleDue(Pilot.PilotId, Pilot.SystemId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        }
    }

    public void Relocate(DockedPilot destination, IReadOnlyList<StaticSpaceObject> destinationObjects)
    {
        using (space.UseSystem(Pilot.SystemId))
        {
            bool enteringSpace = Pilot.Position is null && destination.Position is not null;
            bool keepBallpark = InBallpark && destination.Position is not null && Pilot.SystemId == destination.SystemId;
            bool wasWarping = _navigation.Warp is not null || _navigation.WarpDestination is not null;
            LeaveSpace(keepBallpark, keepShieldPassword: destination.ShipId == Pilot.ShipId && destination.Position is not null);
            if (!keepBallpark)
            {
                Updates.Clear();
            }
            Pilot = destination;
            Scene.ReplaceObjects(destinationObjects);
            ModuleEffects.SetBaseFlight(destination.Flight);
            _navigation = new();
            _simulatedStamp = Stamp;
            _travel.Reset();
            if (enteringSpace)
            {
                _travel.ExpectArrival();
            }
            if (wasWarping)
            {
                WarpEffect(Pilot.ShipId, false);
            }
            if (keepBallpark)
            {
                // This is an actual teleport, so observers need absolute setters
                // rather than predicting a course across the intervening distance.
                Update(
                    new DestinyCommand.SetBallPosition(
                        Pilot.ShipId,
                        destination.Position!.X,
                        destination.Position.Y,
                        destination.Position.Z
                    )
                );
                Update(new DestinyCommand.SetBallVelocity(Pilot.ShipId, 0, 0, 0));
                Update(new DestinyCommand.Stop(Pilot.ShipId));
                // Michelle retains this park and skips a SetState after another command at the same tick.
                // Diff the contacts the viewer actually has against the destination grid.
                _travel.ArrivedAt(_simulatedStamp);
                RefreshVisibleAsteroids();
                RefreshWrecks();
                RefreshMissiles();
                RefreshNpcs();
                RefreshPeersCore();
            }
        }
    }

    internal void RelocateAbyssal(DockedPilot destination, IReadOnlyList<StaticSpaceObject> objects)
    {
        bool samePark = InBallpark && Pilot.SystemId == destination.SystemId;
        var previous = Scene.Objects;
        Relocate(destination, objects);
        if (samePark)
        {
            foreach (var removed in previous.ExceptBy(objects.Select(o => o.Id), o => o.Id))
            {
                Update(new DestinyCommand.RemoveBall(removed.Id, false));
            }
            var added = objects.ExceptBy(previous.Select(o => o.Id), o => o.Id).ToArray();
            if (added.Length != 0)
            {
                Update(new DestinyCommand.AddBalls(Ballpark.AddObjects(added, Stamp)));
            }
        }
    }

    public void StartTranslocation(
        IPilotTranslocation travel,
        TranslocationTarget target,
        IReadOnlyList<StaticSpaceObject> destinationObjects
    ) => StartSpaceTransfer(DeveloperTransfer(travel, target, destinationObjects));

    private TranslocationTransit DeveloperTransfer(
        IPilotTranslocation travel,
        TranslocationTarget target,
        IReadOnlyList<StaticSpaceObject> destinationObjects
    ) =>
        new(
            () =>
            {
                var moved = travel.Move(Pilot.PilotId, Pilot.ShipId, target);
                return new(moved.Pilot, [moved.ShipChange]);
            },
            target.System.Id,
            destinationObjects,
            0
        );

    private void StartSpaceTransfer(TranslocationTransit transit)
    {
        if (SkyhookRaidLinkActive)
        {
            throw new InvalidDataException(SkyhookShipLinkRules.TravelBlock);
        }
        if (EntosisActive)
        {
            throw new InvalidDataException("Wait for the paid Entosis cycle to finish before translocating.");
        }
        using (space.UseSystem(Pilot.SystemId))
        {
            bool wasWarping = _navigation.Warp is not null || _navigation.WarpDestination is not null;
            CancelSelfDestruct();
            _navigation = new();
            _simulatedStamp = Stamp;
            _travel.BeginTranslocation(transit, Stamp);
            if (wasWarping)
            {
                WarpEffect(Pilot.ShipId, false);
            }
            Update(new DestinyCommand.Stop(Pilot.ShipId));
            Update(new DestinyCommand.TranslocationOut(Pilot.ShipId, transit.SystemId, TranslocationDurationTicks * 1000));
            space.Publish(CreateContact());
        }
    }

    public void QueueTranslocationAfterSourceState(
        IPilotTranslocation travel,
        TranslocationTarget target,
        IReadOnlyList<StaticSpaceObject> destinationObjects
    )
    {
        _travel.QueueTranslocation(DeveloperTransfer(travel, target, destinationObjects));
    }

    public void SourceStatePublished() => _travel.SourceStatePublished(Stamp);

    internal void GateDeparturePublished() => _travel.GateDeparturePublished(clock.GetTimestamp());

    internal void CapitalDeparturePublished() => _travel.CapitalDeparturePublished(clock.GetTimestamp());

    public void StartPendingTranslocation()
    {
        using (space.UseSystem(Pilot.SystemId))
        {
            if (_travel.DepartureReady(Stamp) is { } pending)
            {
                StartSpaceTransfer(pending);
            }
        }
    }

    public SpaceTransfer? CompleteTranslocation()
    {
        using (space.UseSystem(Pilot.SystemId))
        {
            if (_travel.TranslocationDue(Stamp, clock) is not { } transit)
            {
                return null;
            }
            SpaceTransfer moved;
            try
            {
                moved = transit.Move();
            }
            catch (InvalidDataException error) when (transit.Capital)
            {
                _travel.CancelTranslocation();
                SnapshotCore();
                NotificationsBeforeFlight.Add(new JumpCancelled(error.Message));
                return null;
            }
            Relocate(moved.Pilot, transit.Objects);
            _travel.CompleteTranslocation();
            return moved;
        }
    }

    private void SetPosition(SpacePosition? position)
    {
        var currentSystem = Pilot.CurrentSystem ?? (Pilot.InStructure ? Pilot.Home.System : null);
        world.SetPosition(Pilot.ShipId, position, currentSystem?.Id);
        Pilot = Pilot with { Position = position, CurrentSystem = position is null ? null : currentSystem };
    }

    public void Snapshot()
    {
        using (space.UseSystem(Pilot.SystemId))
        {
            SnapshotCore();
        }
    }

    private void SnapshotCore()
    {
        if (_structureObserver is not null)
        {
            Scene.SnapshotStructure(SceneContext);
            return;
        }
        if (Pilot.InStructure)
        {
            long structureId = Pilot.DockedLocationId;
            var addition = Ballpark.AddObjects(Scene.Objects, Stamp);
            if (!Scene.Objects.Any(body => body.Id == structureId))
            {
                throw new InvalidDataException("The docked structure is no longer in this system.");
            }
            Updates.Add(
                new(
                    Stamp,
                    new DestinyCommand.SetState(
                        new(addition.State, structureId, addition.Slims, new SolarSystemSlim(Pilot.SystemId), addition.Damage)
                    )
                )
            );
            Scene.ResetStructureObservers();
            RefreshStructureObservers();
            return;
        }
        // A new source SetState would run the client's asynchronous DoBallClear
        // and finalize the active jump camera before destination arrival.
        if (SourceSceneLocked)
        {
            return;
        }
        Checkpoint();
        RefreshCynos();
        RefreshShipcaster();
        if (!InBallpark && Pilot.Position is { } position)
        {
            // A legacy save or a disconnect during warp can leave the ship inside a rigid body.
            foreach (var body in Scene.Objects.Where(o => o.GroupId != AsteroidDefinitions.BeltGroup))
            {
                var radial = position - body.Position;
                if (!body.Solid)
                {
                    continue;
                }
                if (body.Collision is { } geometry)
                {
                    var cleared = geometry.Unstick(radial, Pilot.Flight.ShipRadius);
                    if (cleared != radial)
                    {
                        position = body.Position + cleared;
                        SetPosition(position);
                    }
                    continue;
                }
                double surface = body.Radius + Pilot.Flight.ShipRadius;
                if (radial.Length < surface - 0.01)
                {
                    position = body.Position + (radial.Length < 1 ? new SpacePosition(1, 0, 0) : radial.Unit) * (surface + 1);
                    SetPosition(position);
                }
            }
        }
        bool entering = !InBallpark;
        InBallpark = true;
        SynchronizeGateCloak();
        bool arriving = _travel.BeginArrival(entering, Stamp);
        RefreshTether();
        PublishMotion();
        var contact = CreateContact();
        space.Publish(contact);
        Snapshot(space.Peers(Pilot), contact);
        if (arriving)
        {
            if (_travel.TranslocationArrival)
            {
                Update(new DestinyCommand.SpecialEffect(Pilot.ShipId, null, null, null, null, "effects.JumpDriveIn", false, true, false));
                _travel.ArrivalEffectSent();
            }
            else
            {
                if (_travel.WormholeArrival is long wormhole)
                {
                    Update(
                        new DestinyCommand.SpecialEffect(wormhole, null, null, null, null, "effects.WormholeActivity", false, true, false)
                    );
                }
                else if (_travel.Arrival is { } arrival)
                {
                    Effects.GateActivity(arrival.GateId, arriving: true);
                }
                ArrivalEffect(Pilot.ShipId);
            }
        }
    }

    private void Snapshot(ShipContact[] peers, ShipContact own) => Scene.Snapshot(SceneContext, peers, own);

    private void ApplyCourse(ShipContact ship) => Scene.ApplyCourse(SceneContext, ship);

    private void WarpEffect(long id, bool start) => Effects.WarpEffect(id, start);

    private void SetAtRest() => _navigation.SetAtRest();

    private void Update(DestinyCommand command)
    {
        var update = new StampedDestinyUpdate(_simulatedStamp, command);
        Updates.Add(update);
        space.RecordOrder(Pilot.ShipId, update);
    }

    private PilotCallResult.Failure? TravelFailure(CrimewatchTravel action, int? destination = null) =>
        FlightTravel.CheckPermission(crimewatch, Pilot.PilotId, action, destination);

    public PilotCallResult StartJump(FlightCommand.Jump request, ISystemObjects systems, bool automatic = false)
    {
        if (SubcapitalFieldSpooling)
        {
            return new PilotCallResult.Failure("Wait for the micro-jump spool to finish before jumping.");
        }
        if (CapitalModuleActive)
        {
            return new PilotCallResult.Failure("Wait for the active capital module to finish before jumping.");
        }
        if (EntosisActive)
        {
            return new PilotCallResult.Failure("Wait for the paid Entosis cycle to finish before jumping.");
        }
        Checkpoint();
        if (SkyhookRaidLinkActive)
        {
            return new PilotCallResult.Failure(SkyhookShipLinkRules.TravelBlock);
        }
        var departure = _travel.PrepareGate(
            new(Pilot, InBallpark, InWarp, _navigation.WarpDestination is not null),
            request,
            Scene.Objects,
            systems,
            crimewatch
        );
        if (departure.Destination is not { } transit)
        {
            return departure.Result;
        }
        if (CapitalTravelRules.RestrictedCapital(Pilot.ShipGroupId))
        {
            try
            {
                gates?.CheckJump(Pilot.PilotId, Pilot.ShipId);
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        // Keep the source scene alive for the camera handoff before transferring the pilot.
        CancelSelfDestruct();
        CancelGateCloak();
        EndUndockProtection(publish: false);
        if (!automatic)
        {
            PilotNavigationRevision++;
        }
        _travel.BeginGate(transit, Stamp, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        // Keep incoming tackle available for the authoritative transfer check.
        tackle?.Disconnect(Pilot.PilotId, Pilot.ShipId);
        electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        SetAtRest();
        Update(new DestinyCommand.Stop(Pilot.ShipId));
        DepartureEffect(Pilot.ShipId, transit.SourceId, transit.System.Id);
        space.Publish(CreateContact());
        return PilotCallResult.None;
    }

    internal void StartWormholeJump(long entrance, IWormholeTravel travel, ISystemObjects systems)
    {
        if (CapitalModuleActive)
        {
            throw new InvalidDataException("Wait for the active capital module to finish before jumping.");
        }
        if (EntosisActive)
        {
            throw new InvalidDataException("Wait for the paid Entosis cycle to finish before jumping.");
        }
        Checkpoint();
        if (SkyhookRaidLinkActive)
        {
            throw new InvalidDataException(SkyhookShipLinkRules.TravelBlock);
        }
        if (!CanUseSelfModules || InWarp || PreparingWarp || MicroJumpSpooling)
        {
            throw new InvalidDataException("Wait until your ship is ready to enter the wormhole.");
        }
        var destination = travel.Prepare(Pilot.PilotId, Pilot.ShipId, entrance);
        var objects = systems.Load(destination.System.Id);
        CancelSelfDestruct();
        CancelGateCloak();
        EndUndockProtection(publish: false);
        PilotNavigationRevision++;
        _travel.BeginGate(
            new(entrance, destination.Exit, destination.System, objects, travel),
            Stamp,
            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
        );
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        tackle?.Cancel(Pilot.PilotId, Pilot.ShipId);
        electronicWarfare?.Cancel(Pilot.PilotId, Pilot.ShipId, incoming: true);
        SetAtRest();
        Update(new DestinyCommand.Stop(Pilot.ShipId));
        Update(
            new DestinyCommand.WormholeJumpOut(
                Pilot.ShipId,
                entrance,
                destination.DestinationClass,
                destination.System.Id,
                JumpDurationTicks * 1000
            )
        );
        space.Publish(CreateContact());
    }

    public bool CompleteJump()
    {
        if (_travel.GateDue(Stamp, clock) is not { } jump)
        {
            return false;
        }
        var position = GateTravelRules.Arrival(Pilot.ShipId, jump.Exit.Position, jump.Exit.Radius, Pilot.Flight.ShipRadius);
        if (jump.Wormhole is { } wormhole)
        {
            try
            {
                position = wormhole.Transfer(Pilot.PilotId, Pilot.ShipId, jump.SourceId, jump.Exit.Id).Position!;
            }
            catch (InvalidDataException)
            {
                _travel.Reset();
                _wormholeJumpCancelled = true;
                return false;
            }
        }
        else
        {
            try
            {
                if (jump.Shipcaster is { } shipcaster)
                {
                    position = shipcaster(Pilot.PilotId, Pilot.ShipId).Position!;
                }
                else if (jump.Bridge is { } bridge)
                {
                    position = bridge.Transfer(Pilot.PilotId, Pilot.ShipId, jump.SourceId, jump.Exit.Id).Position!;
                }
                else if (gates is not null)
                {
                    position = gates.Transfer(Pilot.PilotId, Pilot.ShipId, jump.SourceId, jump.Exit.Id).Position!;
                }
                else
                {
                    world.SetPosition(Pilot.ShipId, position, jump.System.Id);
                }
            }
            catch (InvalidDataException error)
            {
                _travel.Reset();
                Snapshot();
                NotificationsBeforeFlight.Add(new JumpCancelled(error.Message));
                return false;
            }
        }
        LeaveSpace();
        Scene.ReplaceObjects(jump.Objects);
        if (jump.Wormhole is not null)
        {
            Scene.RefreshAnomalies(SceneContext, [jump.Exit]);
        }
        Pilot = Pilot with { Position = position, CurrentSystem = jump.System };
        _travel.CompleteGate(
            jump.Exit.Id,
            clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
            jump.Wormhole is not null,
            jump.Shipcaster is not null
        );
        return true;
    }

    // SubwayService reads graphicInfo[0] to preload the skybox and attach the destination camera.
    private void DepartureEffect(long shipId, long gateId, int systemId) =>
        Effects.DepartureEffect(shipId, gateId, systemId, JumpDurationTicks * 1000);

    // SubwayService completes the gate transition. JumpIn supplies the ship flash.
    private void ArrivalEffect(long shipId) => Effects.ArrivalEffect(shipId);

    private SpacePosition DeadspaceDestination(SpacePosition requested)
    {
        if (
            resourceWars?.Site(Pilot.SystemId) is { } expedition
            && requested.DistanceTo(expedition.Position + ResourceWarsRules.PocketOffset) <= ResourceWarsRules.PocketRange
        )
        {
            return expedition.Position;
        }
        var origin = Pilot.Position!;
        var destination = missions?.WarpDestination(Pilot.SystemId, origin, requested) ?? requested;
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (destination == requested)
        {
            destination = dedComplexes?.WarpDestination(Pilot.SystemId, origin, requested, now, Pilot.PilotId) ?? requested;
        }
        return destination == requested ? complexes?.Redirect(Pilot.SystemId, requested, now) ?? requested : destination;
    }

    private PilotCallResult StartWarp(
        long target,
        double range,
        out FleetFormationDestination? formation,
        SpacePosition? coordinates = null,
        bool accelerationGate = false,
        IReadOnlyList<StaticSpaceObject>? landingObstacles = null,
        SpacePosition? formationLanding = null
    )
    {
        formation = null;
        if (SkyhookRaidLinkActive)
        {
            return new PilotCallResult.Failure(SkyhookShipLinkRules.TravelBlock);
        }
        if (AbyssalRules.IsSystem(Pilot.SystemId))
        {
            return new PilotCallResult.Failure("Warp is unavailable inside Abyssal Deadspace. Use the conduit.");
        }
        if (!double.IsFinite(range) || range is < 0 or > NavigationState.MaximumWarpRange)
        {
            return PilotCallResult.Unsupported;
        }
        if (TravelFailure(CrimewatchTravel.Warp) is { } blocked)
        {
            return blocked;
        }
        var surveillance = ess?.Site(Pilot.SystemId);
        if (
            !accelerationGate
            && surveillance is { } field
            && Pilot.Position is { } inSpace
            && inSpace.DistanceTo(field.Bank.Position) <= EssRules.InhibitionRadius
        )
        {
            return new PilotCallResult.Failure("The ESS warp disruption field prevents your ship from warping.");
        }
        RefreshTackle(true);
        if (SpatialStatus.FieldScrambledUntil > clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
        {
            return new PilotCallResult.Failure("The capital micro jump field prevents your ship from warping.");
        }
        if (MicroJumpSpooling || ModuleCloaked && !SpatialStatus.WarpSafe)
        {
            return new PilotCallResult.Failure("The active cloak or micro-jump spool prevents warp.");
        }
        if (ModuleEffects.WarpBlocked || accelerationGate && ModuleEffects.IncomingTackle.Any(t => t.Module.Strength > 0))
        {
            return new PilotCallResult.Failure("Warp disruption is stronger than your ship's warp core strength.");
        }
        if (
            interdiction is not null
            && Pilot.Position is { } source
            && interdiction.Resolve(Pilot.ShipId, Pilot.SystemId, source, source, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()).Blocked
        )
        {
            return new PilotCallResult.Failure("Your ship is inside a warp disruption bubble.");
        }
        var body = Scene.Objects.FirstOrDefault(item => item.Id == target);
        if (
            body is null
            && coordinates is null
            && VisibleNpcs.FirstOrDefault(n => n.Id == target && n.Role is NpcRole.MilitiaHub or NpcRole.MilitiaObjective) is { } hub
        )
        {
            body = new(hub.Id, hub.TypeId, hub.GroupId, hub.CategoryId, hub.CorporationId, hub.Position, hub.Radius);
        }
        if (!InBallpark || Pilot.Position is not { } origin || body is null && coordinates is null)
        {
            return PilotCallResult.Unsupported;
        }
        var anchor = coordinates ?? CelestialWarpPoint.Resolve(body!, origin);
        if (!accelerationGate && surveillance is { } site && anchor.DistanceTo(site.Bank.Position) <= EssRules.PocketBoundary)
        {
            anchor = site.Beacon.Position;
            formationLanding = null;
        }
        if (!double.IsFinite(anchor.X) || !double.IsFinite(anchor.Y) || !double.IsFinite(anchor.Z))
        {
            return PilotCallResult.Unsupported;
        }
        float radius = Pilot.Flight.ShipRadius;
        SpacePosition? landing = null;
        bool redirected = false;
        if (!accelerationGate)
        {
            // Duplicate active orders return before this point, so one accepted order samples one endpoint.
            var offset = WarpCourse.SampleLandingOffset(Random.Shared);
            try
            {
                landing = formationLanding ?? WarpCourse.NominalLandingPoint(radius, origin, anchor, range) + offset;
                if (landingObstacles is not null)
                {
                    landing = SiteWarpInRules.ResolveLanding(radius, origin, landing, landingObstacles);
                }
                else if ((coordinates is null || formationLanding is not null) && body is { Solid: true })
                {
                    landing = SiteWarpInRules.ResolveLanding(radius, origin, landing, [body]);
                }
                var destination = DeadspaceDestination(anchor);
                if (destination == anchor)
                {
                    var checkedLanding = DeadspaceDestination(landing);
                    if (checkedLanding != landing)
                    {
                        destination = checkedLanding;
                    }
                }
                if (destination != anchor)
                {
                    redirected = true;
                    anchor = destination;
                    landing = WarpCourse.NominalLandingPoint(radius, origin, anchor, 0) + offset;
                }
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        var navigation = _navigation.Copy();
        if (!navigation.StartWarpPoint(Pilot.ShipId, Pilot.Flight, origin, anchor, target, range, _simulatedStamp, landing))
        {
            return PilotCallResult.Unsupported;
        }
        if (interdiction is not null)
        {
            var outcome = interdiction.Resolve(
                Pilot.ShipId,
                Pilot.SystemId,
                Pilot.Position!,
                navigation.WarpDestination!,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc()
            );
            if (outcome.Blocked)
            {
                return new PilotCallResult.Failure("Your ship is inside a warp disruption bubble.");
            }
            navigation.RedirectWarp(outcome.Destination);
        }
        if (accelerationGate)
        {
            long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            if (MilitiaComplexRules.IsGate(target) && complexes is not null)
            {
                complexes.Gate(Pilot.PilotId, target, now, coordinates!);
            }
            else if (!ResourceWarsRules.IsGate(target))
            {
                var activation =
                    DedComplexRules.IsGate(target) && dedComplexes is not null
                        ? dedComplexes.ActivateGate(Pilot.PilotId, target, coordinates!, now)
                        : missions!.ActivateGate(Pilot.PilotId, target, coordinates!);
                _gateInventoryChanges.AddRange(activation.Items);
            }
        }
        else if (warpDrive is not null)
        {
            long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
            try
            {
                var payment = warpDrive.Activate(Pilot.PilotId, Pilot.ShipId, Pilot.Position!.DistanceTo(navigation.WarpDestination!), now);
                navigation.LimitWarpDistance(Pilot.Position!, payment.Distance);
                NotificationsBeforeFlight.Add(
                    new ModuleAttributesChanged([
                        new(Pilot.PilotId, new DogmaItemKey.Item(Pilot.ShipId), DogmaAttributeId.CapacitorCharge, now, payment.Capacitor),
                    ])
                );
            }
            catch (InvalidDataException error)
            {
                return new PilotCallResult.Failure(error.Message);
            }
        }
        CancelSelfDestruct(SelfDestructNotice.WarpCancelled);
        _navigation = navigation;
        ReleaseTether();
        missiles?.Cancel(Pilot.PilotId, Pilot.ShipId);
        drones?.Release(Pilot.PilotId, Pilot.ShipId);
        var contact = CreateContact();
        ApplyCourse(contact);
        _accelerationGateWarp = accelerationGate;
        // WarpLoop prepares the tunnel while aligning, then observes Destiny's positive
        // effect stamp to trigger the camera and acceleration sequence on the client.
        WarpEffect(Pilot.ShipId, true);
        space.Publish(contact);
        if (landing is not null)
        {
            formation = new(anchor, landing, redirected);
        }
        return PilotCallResult.None;
    }

    public PilotCallResult Execute(FlightCommand command, bool automatic = false) => Execute(command, automatic, out _);

    internal PilotCallResult Execute(FlightCommand command, bool automatic, out FleetFormationDestination? formation)
    {
        using (space.UseSystem(Pilot.SystemId))
        {
            try
            {
                var result = ExecuteCommand(command, out formation);
                if (command is not FlightCommand.RefreshState && result is PilotCallResult.Success)
                {
                    CancelGateCloak();
                    if (command is not (FlightCommand.Undock or FlightCommand.Stop))
                    {
                        EndUndockProtection(publish: false);
                    }
                }
                if (!automatic && command is not FlightCommand.RefreshState && result is PilotCallResult.Success)
                {
                    PilotNavigationRevision++;
                }
                return result;
            }
            finally
            {
                PublishMotion();
                if (InBallpark && !_destroying)
                {
                    space.Publish(CreateContact());
                }
            }
        }
    }

    private PilotCallResult ExecuteCommand(FlightCommand command, out FleetFormationDestination? formation)
    {
        formation = null;
        if (command is not (FlightCommand.RefreshState or FlightCommand.Stop) && AnalysisLinkActive)
        {
            return new PilotCallResult.Failure("Wait for the Rogue Analysis Beacon link to release the ship.");
        }
        if (
            command is FlightCommand.WarpTo or FlightCommand.WarpToPoint or FlightCommand.ActivateAccelerationGate
            && TournamentRestricts(TournamentRestrictions.Warp)
        )
        {
            return new PilotCallResult.Failure("The tournament referee has restricted warping.");
        }
        if (
            command
                is FlightCommand.AlignTo
                    or FlightCommand.AlignToPoint
                    or FlightCommand.ApproachBookmark
                    or FlightCommand.GoToPoint
                    or FlightCommand.Heading
                    or FlightCommand.Follow
                    or FlightCommand.Speed { Fraction: > 0 }
            && TournamentRestricts(TournamentRestrictions.Movement)
        )
        {
            return new PilotCallResult.Failure("The tournament referee has restricted movement.");
        }
        if (command is not (FlightCommand.RefreshState or FlightCommand.Stop) && CapitalModuleActive && !CanNavigateInSiege(command))
        {
            return new PilotCallResult.Failure("Wait for the active capital module to finish before moving the ship.");
        }
        if (
            EntosisActive
            && command
                is FlightCommand.WarpTo
                    or FlightCommand.WarpToPoint
                    or FlightCommand.Dock
                    or FlightCommand.Jump
                    or FlightCommand.ActivateAccelerationGate
        )
        {
            return new PilotCallResult.Failure("Wait for the paid Entosis cycle to finish before travelling.");
        }
        if (
            MicroJumpSpooling
            && command is not FlightCommand.RefreshState
            && (SubcapitalFieldSpooling || command is not (FlightCommand.Speed or FlightCommand.Stop))
        )
        {
            return new PilotCallResult.Failure("Wait for the micro-jump spool to finish before navigating.");
        }
        if (ModuleCloaked && command is FlightCommand.Dock or FlightCommand.Jump or FlightCommand.ActivateAccelerationGate)
        {
            return new PilotCallResult.Failure("Decloak before docking or using a gate.");
        }
        if (Translocating && command is not FlightCommand.RefreshState)
        {
            return new PilotCallResult.Failure("Wait for translocation to finish before navigating.");
        }
        if (command is FlightCommand.Undock undock && Pilot.Position is null && undock.ShipId == Pilot.ShipId)
        {
            _simulatedStamp = Stamp;
            var launch = StationUndocking.Launch(Pilot, Random.Shared);
            SetPosition(launch.Position);
            _navigation.SetHeading(launch.Direction.X, launch.Direction.Y, launch.Direction.Z);
            _navigation.SetVelocity(launch.Velocity);
            BeginUndockProtection();
            return PilotCallResult.None;
        }
        if (command is FlightCommand.RefreshState && Pilot.InStructure)
        {
            Snapshot();
            return PilotCallResult.None;
        }
        if (command is FlightCommand.Undock || Pilot.Position is null)
        {
            return PilotCallResult.Unsupported;
        }
        Checkpoint();
        if (command is FlightCommand.Dock or FlightCommand.ActivateAccelerationGate && SkyhookRaidLinkActive)
        {
            return new PilotCallResult.Failure(SkyhookShipLinkRules.TravelBlock);
        }
        if (_navigation.WarpDestination is not null && command is FlightCommand.Stop)
        {
            _navigation.CancelAlignment();
            WarpEffect(Pilot.ShipId, false);
        }
        if (
            (_travel.Gate is not null || _navigation.Warp is not null || _navigation.WarpDestination is not null)
            && command is not FlightCommand.RefreshState
        )
        {
            // The native docking navigator retries its warp order on a timer.
            // Acknowledge the same destination without restarting the active course.
            if (_travel.Gate is null && command is FlightCommand.WarpTo retry)
            {
                return _navigation.WarpOrder == (retry.TargetId, retry.Range) ? PilotCallResult.None : PilotCallResult.Unsupported;
            }
            if (_travel.Gate is null && command is FlightCommand.WarpToPoint pointRetry)
            {
                return _navigation.WarpOrder == (pointRetry.OrderId, pointRetry.Range) ? PilotCallResult.None : PilotCallResult.Unsupported;
            }
            if (_travel.Gate is null && command is FlightCommand.ActivateAccelerationGate gateRetry)
            {
                return _navigation.WarpOrder == (gateRetry.GateId, 0d) ? PilotCallResult.None : PilotCallResult.Unsupported;
            }
            return PilotCallResult.Unsupported;
        }
        switch (command)
        {
            case FlightCommand.ActivateAccelerationGate gate
                when missions is not null
                    || dedComplexes is not null
                    || complexes is not null
                    || ess?.Enabled == true
                    || resourceWars is not null:
                try
                {
                    if (!CanTarget)
                    {
                        return new PilotCallResult.Failure("Wait until your ship can navigate before activating the gate.");
                    }
                    long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
                    if (ResourceWarsRules.IsGate(gate.GateId) && resourceWars is not null)
                    {
                        var arrival = resourceWars.Gate(ResourceWarsPilot, gate.GateId);
                        var result = StartWarp(gate.GateId, 0, out _, arrival.Position, accelerationGate: true);
                        if (result == PilotCallResult.None)
                        {
                            _resourceWarsArrival = arrival.InstanceId;
                        }
                        return result;
                    }
                    if (EssRules.IsGateId(gate.GateId) && ess?.Enabled == true)
                    {
                        var pilot = new EssPilot(
                            Pilot.PilotId,
                            Pilot.ShipId,
                            _connectionId,
                            Pilot.SystemId,
                            Pilot.ShipTypeId,
                            Pilot.Position,
                            CanTarget && !Cloaked
                        );
                        var arrival = ess.Enter(pilot, gate.GateId, Pilot.Flight.ShipRadius);
                        return StartWarp(gate.GateId, 0, out _, arrival, accelerationGate: true);
                    }
                    if (MilitiaComplexRules.IsGate(gate.GateId) && complexes is not null)
                    {
                        return StartWarp(gate.GateId, 0, out _, complexes.Gate(Pilot.PilotId, gate.GateId, now), accelerationGate: true);
                    }
                    var destination =
                        DedComplexRules.IsGate(gate.GateId) && dedComplexes is not null
                            ? dedComplexes.Gate(Pilot.PilotId, gate.GateId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc())
                            : missions?.Gate(Pilot.PilotId, gate.GateId)
                                ?? throw new InvalidDataException("This acceleration gate is unavailable.");
                    return StartWarp(gate.GateId, 0, out _, destination.Destination, accelerationGate: true);
                }
                catch (InvalidDataException error) when (error.InnerException is MissionGateLockException denial)
                {
                    return MissionGateHandler.Locked(denial);
                }
                catch (InvalidDataException error) when (error.InnerException is MissionGateShipException denial)
                {
                    bool hasDungeonGate = Scene.Objects.Any(item => item.Id == gate.GateId && item.DungeonObjectId is > 0);
                    return MissionGateHandler.ShipDenied(denial, hasDungeonGate);
                }
                catch (InvalidDataException error)
                {
                    return new PilotCallResult.Failure(error.Message);
                }
            case FlightCommand.WarpTo warp:
                return StartWarp(warp.TargetId, warp.Range, out formation);
            case FlightCommand.WarpToPoint point:
                return StartWarp(
                    point.OrderId,
                    point.Range,
                    out formation,
                    point.Position,
                    landingObstacles: point.LandingObstacles,
                    formationLanding: point.FormationLanding
                );
            case FlightCommand.RefreshState:
                Snapshot();
                return PilotCallResult.None;
            case FlightCommand.AlignTo align:
                var alignTarget =
                    Scene.Objects.FirstOrDefault(body => body.Id == align.TargetId && body.IsGlobal) ?? NavigationTarget(align.TargetId);
                return alignTarget is null ? PilotCallResult.Unsupported : AlignTo(alignTarget.Position);
            case FlightCommand.AlignToPoint align:
                return AlignTo(align.Position);
            case FlightCommand.ApproachBookmark bookmark:
                return ApproachBookmark(bookmark);
            case FlightCommand.GoToPoint point when InBallpark && Pilot.Position is { } origin:
                return GoToPoint(origin, point.Position);
            case FlightCommand.Heading(var x, var y, var z):
                if (!_navigation.SetHeading(x, y, z))
                {
                    return PilotCallResult.Unsupported;
                }
                Update(new DestinyCommand.GotoDirection(Pilot.ShipId, x, y, z));
                Update(new DestinyCommand.SetSpeedFraction(Pilot.ShipId, _navigation.SpeedFraction));
                return PilotCallResult.None;
            case FlightCommand.Follow(var target, var standOff, var orbit) when NavigationTarget(target) is { } follow:
                return Follow(follow, standOff, orbit);
            case FlightCommand.Speed(var fraction):
                bool resumeHeading = _navigation.Direction is null && fraction > 0;
                if (!_navigation.SetSpeed(fraction))
                {
                    return PilotCallResult.Unsupported;
                }
                if (resumeHeading)
                {
                    var heading = _navigation.LastHeading;
                    Update(new DestinyCommand.GotoDirection(Pilot.ShipId, heading.X, heading.Y, heading.Z));
                }
                Update(new DestinyCommand.SetSpeedFraction(Pilot.ShipId, fraction));
                return PilotCallResult.None;
            case FlightCommand.Stop:
                _navigation.Stop();
                Update(new DestinyCommand.Stop(Pilot.ShipId));
                return PilotCallResult.None;
            case FlightCommand.Dock(var station, var ship) dock
                when ship == Pilot.ShipId
                    && station > 0
                    && Scene.Objects.FirstOrDefault(o =>
                        o.Id == station
                        && o.CategoryId is (int)InventoryCategory.Station or Eden.Gameplay.Structures.StructureRules.CategoryId
                    )
                        is { } destination:
                if (TravelFailure(CrimewatchTravel.Dock) is { } denied)
                {
                    return denied;
                }
                if (
                    !dock.RemoteStationDock && !NearEnoughToDock(destination)
                    || dock.RemoteStationDock && (docking is null || destination.CategoryId != (int)InventoryCategory.Station)
                    || docking is null && (station != Pilot.StationId || Pilot.SystemId != Pilot.HomeSystemId)
                )
                {
                    return PilotCallResult.Unsupported;
                }
                if (docking is not null)
                {
                    var attempt = dock.RemoteStationDock
                        ? docking.RequestStaffStationDock(Pilot.PilotId, ship, station)
                        : docking.RequestDock(Pilot.PilotId, ship, station);
                    switch (attempt)
                    {
                        case DockingAttempt.Docked docked:
                            Pilot = docked.Pilot;
                            break;
                        case DockingAttempt.Denied failure:
                            return new PilotCallResult.NamedFailure(
                                "DockingRequestDenied",
                                new StructureDockingDenialValues(failure.Reason, failure.Message)
                            );
                        default:
                            throw new InvalidOperationException("Unknown docking result.");
                    }
                }
                else
                {
                    SetPosition(null);
                }
                LeaveSpace();
                _navigation.Dock();
                return PilotCallResult.None;
            default:
                return PilotCallResult.Unsupported;
        }
    }

    private PilotCallResult AlignTo(SpacePosition target)
    {
        if (!InBallpark || !_navigation.AlignTo(Pilot.Position!, target))
        {
            return PilotCallResult.Unsupported;
        }
        var heading = _navigation.LastHeading;
        Update(new DestinyCommand.GotoDirection(Pilot.ShipId, heading.X, heading.Y, heading.Z));
        Update(new DestinyCommand.SetSpeedFraction(Pilot.ShipId, _navigation.SpeedFraction));
        return PilotCallResult.None;
    }

    private PilotCallResult ApproachBookmark(FlightCommand.ApproachBookmark bookmark)
    {
        if (!InBallpark || Pilot.Position is not { } position)
        {
            return new PilotCallResult.Failure("Enter space before approaching a bookmark.");
        }
        var target = bookmark.ItemId is long item ? ApproachTarget(item) : null;
        var destination = target?.Position ?? bookmark.Position;
        if (destination is null)
        {
            return new PilotCallResult.Failure("This bookmark's target is no longer available.");
        }
        double distance = position.DistanceTo(destination);
        if (target is not null)
        {
            distance = distance - target.Radius - Pilot.Flight.ShipRadius;
        }
        if (distance >= BookmarkRules.MaximumApproachDistance)
        {
            return new PilotCallResult.Failure("This bookmark is too far away to approach.");
        }
        if (target is not null)
        {
            return Follow(target, 0, orbit: false);
        }
        return GoToPoint(position, destination);
    }

    private PilotCallResult GoToPoint(SpacePosition origin, SpacePosition point)
    {
        if (!_navigation.GoToPoint(origin, point))
        {
            return PilotCallResult.Unsupported;
        }
        Update(new DestinyCommand.GotoPoint(Pilot.ShipId, point.X, point.Y, point.Z));
        Update(new DestinyCommand.SetSpeedFraction(Pilot.ShipId, _navigation.SpeedFraction));
        return PilotCallResult.None;
    }

    private PilotCallResult Follow(StaticSpaceObject target, double standOff, bool orbit)
    {
        var followed = _navigation.Follow(
            Pilot.ShipId,
            _simulatedStamp,
            Pilot.Position!,
            Pilot.Flight.ShipRadius,
            target,
            standOff,
            orbit,
            InBallpark
        );
        if (followed == NavigationOrderResult.Rejected)
        {
            return PilotCallResult.Unsupported;
        }
        if (followed == NavigationOrderResult.Applied)
        {
            Update(new DestinyCommand.Follow(_navigation.FollowMode, Pilot.ShipId, target.Id, standOff));
            Update(new DestinyCommand.SetSpeedFraction(Pilot.ShipId, 1d));
        }
        return PilotCallResult.None;
    }
}
