using Eden.Data.World.Combat;
using Eden.Data.World.Combat.Npcs;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Thermal;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Combat;

internal readonly record struct CombatRowChange(
    string Table,
    long Id,
    bool Resident = false,
    bool Projection = false,
    int? System = null,
    bool KeepNpcPopulationDeadline = false
);

internal sealed partial class LiveCombatRuntime(
    LiveWorld owner,
    WorldDatabase database,
    bool simulationObjects = true,
    int? systemId = null
)
{
    private const int ProbabilityResolution = 1_000_000;
    private const int RetainedShips = 512;
    private const int RetainedNpcs = 8192;
    private const int RetainedSystems = 256;
    private const int RetainedItemsPerShip = 128;
    private readonly ResidentMap<long, LiveCombatShip> _ships = [];
    private readonly ResidentMap<long, LiveCombatShip> _savedShips = [];
    private readonly ResidentMap<long, LiveCombatNpc> _npcs = [];
    private readonly ResidentMap<long, LiveCombatNpc> _savedNpcs = [];
    private readonly ResidentSet<long> _dirtyShips = [];
    private readonly ResidentSet<long> _dirtyNpcs = [];
    private readonly ResidentSet<long> _staleShips = [];
    private readonly ResidentSet<long> _staleShipFits = [];
    private readonly ResidentSet<long> _staleNpcs = [];
    private readonly ResidentMap<long, long> _itemPilots = [];
    private readonly ResidentMap<long, long> _shipPilots = [];
    private int _internal;
    private ResidentMap<long, LiveAggression>? _aggressions;
    private readonly ResidentSet<long> _dirtyAggressions = [];
    private readonly ResidentMap<(int System, long Encounter), long[]> _guardGroups = [];
    internal bool CanRun => _internal == 0;

    internal static LiveCombatRuntime? Find(string path) => LiveWorld.Find(path)?.Combat;

    internal static LiveCombatRuntime? Find(string path, long pilot) => LiveWorld.Find(path)?.CombatForPilot(pilot);

    private T Execute<T>(Func<T> action, string operation)
    {
        if (systemId is not int system)
        {
            return owner.Run(action, operation);
        }
        using var context = owner.UseSystem(system);
        return owner.Run(action, operation);
    }

    private void Execute(Action action, string operation) =>
        Execute(
            () =>
            {
                action();
                return true;
            },
            operation
        );

    internal LiveCombatShip CurrentShip(long pilotId) => _ships[pilotId];

    internal CombatTimer? NpcTimer(long pilotId)
    {
        return Execute(() => NpcTimerOwned(pilotId), nameof(NpcTimer));
    }

    private CombatTimer? NpcTimerOwned(long pilotId)
    {
        using var ownership = owner.Enter();
        return _ships.GetValueOrDefault(pilotId)?.NpcAggression;
    }

    private bool IndustryProtected(long ship, long now) =>
        owner.Economy.MayHaveIndustrialProtection(now)
        && owner.Economy.Inspect(world => Eden.World.Flight.PilotCapitalTravelStore.ProtectedIndustry(world, ship, now));

    private void RequireIndustryOffense(long ship, long now)
    {
        if (IndustryProtected(ship, now))
        {
            throw new InvalidDataException("P.A.N.I.C. prevents use of offensive modules and drones.");
        }
    }

    internal CombatVolley? Fire(
        long pilotId,
        long moduleId,
        long targetId,
        SpacePosition velocity,
        long now,
        double roll,
        WeaponActivation? activation,
        double? crystalRoll,
        bool banked,
        bool overloaded,
        Func<LiveVolley, ShipHeatSnapshot?, CombatVolley> settleFatal
    )
    {
        return Execute(
            () => FireOwned(pilotId, moduleId, targetId, velocity, now, roll, activation, crystalRoll, banked, overloaded, settleFatal),
            nameof(Fire)
        );
    }

    private CombatVolley? FireOwned(
        long pilotId,
        long moduleId,
        long targetId,
        SpacePosition velocity,
        long now,
        double roll,
        WeaponActivation? activation,
        double? crystalRoll,
        bool banked,
        bool overloaded,
        Func<LiveVolley, ShipHeatSnapshot?, CombatVolley> settleFatal
    )
    {
        using var ownership = owner.Enter();
        if (!CanRun)
        {
            return null;
        }
        Trim();
        using var phase = SessionPerformance.Phase("combat.objects");
        if (!double.IsFinite(roll) || roll is < 0 or >= 1)
        {
            throw new InvalidDataException("Invalid weapon accuracy draw.");
        }
        var ship = Ship(pilotId, now);
        RequireIndustryOffense(ship.ShipId, now);
        var target = Npc(targetId, now);
        if (target is null)
        {
            return null;
        }
        if (target.Role == NpcRole.Sentry)
        {
            throw new InvalidDataException("Sentry guns cannot be targeted.");
        }
        // Mission waves and NPC side effects share the paid shot's world action.
        if (
            target.RequiresEncounterDamageSettlement
            || NpcPopulationRules.IsMining(target.Role)
            || target.Role is NpcRole.Concord or NpcRole.MilitiaHub or NpcRole.MilitiaObjective
        )
        {
            return null;
        }
        var bank = banked ? ship.Banks.Values.FirstOrDefault(b => b.Contains(moduleId)) : null;
        if (bank is null)
        {
            owner.Nanites.RequireAvailable(moduleId, now);
        }
        else
        {
            owner.Nanites.RequireAvailable(bank, now);
        }
        overloaded |= (bank ?? [moduleId]).Any(id => owner.Heat.Selected(pilotId, id, ship.ShipId));
        int count = bank?.Count ?? 1;
        var draws = Enumerable.Range(0, count).Select(index => new TurretDraw(index == 0 ? roll : Draw(), crystalRoll ?? Draw())).ToArray();
        var profiles = overloaded ? OverloadedTurrets(ship, bank ?? [moduleId]) : null;
        double incursionDamage = IncursionSystemEffectStore.At(owner, ship.SystemId, now)?.WeaponDamageMultiplier ?? 1;
        var plan = LiveCombatRules.Fire(
            ship,
            target,
            moduleId,
            banked,
            velocity,
            now,
            draws,
            activation,
            profiles?.Weapons,
            incursionDamage
        );
        ShipHeatSnapshot? heat = null;
        if (profiles is not null)
        {
            if (owner.Nanites.Read(pilotId, ship.ShipId).Any(r => r.Key.CompletesAt > now))
            {
                throw new InvalidDataException("Stop nanite repairs before paying for an overload cycle.");
            }
            heat = owner.Heat.Read(pilotId, ship.ShipId, now);
            foreach (long member in profiles.Weapons.Keys)
            {
                var cycle = new PaidHeatCycle(member, ModuleRack.High, now, plan.Ship.Turrets[member].ReadyAt, profiles.Absorption[member]);
                heat = HeatCycleRules.Start(heat, cycle).State;
            }
        }
        long cycleEnd = checked(now + (long)Math.Ceiling(plan.Volley.Shot.Weapon.CycleMilliseconds * TimeSpan.TicksPerMillisecond));
        plan = plan with
        {
            Ship = plan.Ship with
            {
                NpcAggression = CrimewatchRules.Extend(plan.Ship.NpcAggression ?? new(), cycleEnd, CrimewatchRules.NpcDuration),
            },
        };
        if (plan.Volley.Shot.Destroyed)
        {
            _internal++;
            try
            {
                var result = settleFatal(plan, heat);
                _ships.Remove(pilotId);
                _savedShips.Remove(pilotId);
                RemoveNpc(targetId);
                _aggressions?.Remove(targetId);
                _dirtyAggressions.Remove(targetId);
                RefreshAggression();
                _guardGroups.Clear();
                _contactEpoch++;
                _acquisitions.Clear();
                _systemNpcs.Clear();
                InvalidatePopulationDeadlines("NPC destruction");
                _effectiveNpcs.Clear();
                return result;
            }
            finally
            {
                _internal--;
            }
        }
        Hostility(target, ship, now);
        RecordDroneModule(ship.ShipId, target.Id, now);
        _ships[pilotId] = plan.Ship;
        SetNpc(RepairNpc(plan.Target, now));
        if (heat is not null)
        {
            owner.Heat.PublishResident(ship.ShipId, heat);
        }
        _dirtyShips.Add(pilotId);
        _dirtyNpcs.Add(targetId);
        owner.ObjectsChanged();
        return plan.Volley;
    }

    private static double Draw() =>
        System.Security.Cryptography.RandomNumberGenerator.GetInt32(ProbabilityResolution) / (double)ProbabilityResolution;

    private void Trim()
    {
        // System working sets are evicted at demotion, never halfway through an
        // active scene. The compatibility owner evicts cold systems selectively.
        if (systemId is not null)
        {
            return;
        }
        int ships = RetainedShips;
        int systems = RetainedSystems;
        int npcs = RetainedNpcs;
        int items = checked(ships * RetainedItemsPerShip);
        if (
            _shipPilots.Count >= ships
            || _npcs.Count >= npcs
            || _staleNpcs.Count >= npcs
            || _systemNpcs.Count >= systems
            || _positions.Count >= ships
            || _acquisitionShips.Count >= ships
            || _contacts.Count >= systems
            || _npcSceneIndices.Count >= systems
            || _guardGroups.Count >= npcs
            || _droneSystems.Count >= systems
            || _dronePilots.Count >= ships
            || _dronePlayers.Count >= ships
            || _droneHostilities.Count >= ships
            || _droneCombatTriggers.Count >= ships
            || _liveDrones.Count >= items
            || _itemPilots.Count >= items
        )
        {
            TrimColdDetails();
        }
    }

    private ResidentMap<long, LiveAggression> Aggression()
    {
        if (_aggressions is null)
        {
            _aggressions = owner.Economy.Inspect(
                world =>
                    world
                        .Set<NpcAggression>()
                        .Where(a => systemId == null || world.Set<WorldNpc>().Any(n => n.Id == a.NpcId && n.SystemId == systemId))
                        .ToDictionary(
                            a => a.NpcId,
                            a => new LiveAggression(
                                a.NpcId,
                                a.TargetShipId,
                                a.ReadyAt,
                                a.MissileReadyAt,
                                a.LastShotAt,
                                a.LastTargetId,
                                a.SustainedCycles
                            )
                        ),
                TransactionParticipants.None
            );
        }
        return _aggressions;
    }

    private void RefreshAggression()
    {
        var pending = _aggressions?.Values.Where(a => _dirtyAggressions.Contains(a.NpcId)).ToArray() ?? [];
        _aggressions = null;
        var current = Aggression();
        foreach (var aggression in pending)
        {
            current[aggression.NpcId] = aggression;
        }
    }

    private void Hostility(LiveCombatNpc attacked, LiveCombatShip ship, long now)
    {
        if (
            attacked.Role is NpcRole.Convoy or NpcRole.MissionStructure or NpcRole.Sentry
            || SleeperRules.IgnoresHull(ship.TypeId, attacked.SystemId, attacked.FactionId, attacked.TypeId)
        )
        {
            return;
        }
        long[] members;
        if (attacked.Role == NpcRole.Pirate || attacked.EncounterId == 0)
        {
            members = [attacked.Id];
        }
        else if (!_guardGroups.TryGetValue((attacked.SystemId, attacked.EncounterId), out members!))
        {
            members = Loading(() =>
            {
                return owner.Economy.Inspect(world =>
                    world
                        .Set<WorldNpc>()
                        .Where(n =>
                            n.SystemId == attacked.SystemId
                            && n.EncounterId == attacked.EncounterId
                            && n.Role != NpcRole.Pirate
                            && n.Role != NpcRole.Sentry
                            && n.DestroyedAt == null
                            && n.RetiredAt == null
                        )
                        .Select(n => n.Id)
                        .ToArray()
                );
            });
            _guardGroups[(attacked.SystemId, attacked.EncounterId)] = members;
        }
        var aggression = Aggression();
        List<LiveAggression> additions = [];
        foreach (long id in members)
        {
            if (aggression.ContainsKey(id))
            {
                continue;
            }
            var member = Npc(id, now);
            if (member is null || !member.Available)
            {
                continue;
            }
            if (!double.IsFinite(member.ReactionMilliseconds) || member.ReactionMilliseconds < 0)
            {
                throw new InvalidDataException("Invalid NPC reaction delay.");
            }
            long ready = checked(now + (long)Math.Ceiling(member.ReactionMilliseconds * TimeSpan.TicksPerMillisecond));
            additions.Add(new(id, ship.ShipId, ready, ready, null));
        }
        foreach (var addition in additions)
        {
            aggression[addition.NpcId] = addition;
            _dirtyAggressions.Add(addition.NpcId);
        }
    }

    internal IReadOnlyList<long>? Aggressors(long shipId)
    {
        return Execute(() => AggressorsOwned(shipId), nameof(Aggressors));
    }

    private IReadOnlyList<long>? AggressorsOwned(long shipId)
    {
        using var ownership = owner.Enter();
        if (CanRun)
        {
            Trim();
        }
        return CanRun ? Aggression().Values.Where(a => a.ShipId == shipId).OrderBy(a => a.NpcId).Select(a => a.NpcId).ToArray() : null;
    }

    internal ShipHealth? Health(long pilotId, long now)
    {
        return Execute(() => HealthOwned(pilotId, now), nameof(Health));
    }

    // Called under the system owner after its ordinary health read. A damaged shield
    // changes at exact clock precision; a paid repair invalidates at its saved deadline.
    internal long HealthValidUntil(long pilotId, long now)
    {
        if (!_ships.TryGetValue(pilotId, out var ship) || _staleShips.Contains(pilotId) || _staleShipFits.Contains(pilotId))
        {
            return now;
        }
        long until = long.MaxValue;
        if (ship.Health.Remaining.Shield < ship.Health.Defense.Shield)
        {
            until = now == long.MaxValue ? now : now + 1;
        }
        foreach (var repair in ship.Repairs)
        {
            until = Math.Min(until, repair.CompletesAt);
        }
        return until;
    }

    private ShipHealth? HealthOwned(long pilotId, long now)
    {
        using var ownership = owner.Enter();
        if (!CanRun || systemId is int system && owner.KnownPilotSystem(pilotId) is int known && known != system)
        {
            return null;
        }
        Trim();
        if (ShipInSystem(pilotId, now) is not { } ship)
        {
            return null;
        }
        var settled = ship.SettleRepairs(now);
        if (!ReferenceEquals(ship, settled))
        {
            _ships[pilotId] = settled;
            _dirtyShips.Add(pilotId);
            owner.ObjectsChanged();
        }
        return new(settled.ShipId, settled.Health.Defense, settled.Health.At(now));
    }

    private LiveCombatShip Ship(long pilotId, long now) =>
        ShipInSystem(pilotId, now) ?? throw new InvalidDataException("The ship's system membership changed.");

    private LiveCombatShip? ShipInSystem(long pilotId, long now)
    {
        bool refresh = true;
        LiveCombatShip ship;
        if (!_ships.TryGetValue(pilotId, out var cached))
        {
            ship = Loading(() => LoadShip(pilotId, now));
        }
        else if (_staleShipFits.Contains(pilotId))
        {
            // The resident read imports this pilot's pending combat before rebuilding the fitted graph.
            refresh = !owner.Economy.HasActiveAction;
            ship = refresh ? Loading(() => LoadShip(pilotId, now)) : cached;
        }
        else if (_staleShips.Contains(pilotId))
        {
            ship = Loading(() => ReloadShip(cached, now));
        }
        else
        {
            ship = cached;
            refresh = false;
        }
        var positioned = Positioned(ship);
        if (systemId is int system && positioned.SystemId != system)
        {
            return null;
        }
        if (refresh)
        {
            _savedShips[pilotId] = ship;
            _staleShips.Remove(pilotId);
            _staleShipFits.Remove(pilotId);
        }
        double multiplier = positioned.Position is null
            ? 1
            : IncursionSystemEffectStore.At(owner, positioned.SystemId, now)?.ResonanceMultiplier ?? 1;
        if (positioned.IncursionResonanceMultiplier != multiplier)
        {
            double ratio = multiplier / positioned.IncursionResonanceMultiplier;
            var defense = positioned.Health.Defense;
            positioned = positioned with
            {
                IncursionResonanceMultiplier = multiplier,
                Health = positioned.Health with
                {
                    Defense = defense with
                    {
                        ShieldResonance = defense.ShieldResonance.Scale(ratio),
                        ArmorResonance = defense.ArmorResonance.Scale(ratio),
                    },
                },
            };
        }
        owner.TrackShip(positioned.ShipId, positioned.SystemId, pilotId);
        _ships[pilotId] = positioned;
        return positioned;
    }

    private LiveCombatNpc? Npc(long id, long now)
    {
        if (!_npcs.TryGetValue(id, out var npc) || _staleNpcs.Contains(id))
        {
            npc = Loading(() => LoadNpc(id, now));
            if (npc is not null && systemId is int system && npc.SystemId != system)
            {
                return null;
            }
            if (npc is not null && (npc.Available || _dirtyNpcs.Contains(id)))
            {
                SetNpc(npc);
                _savedNpcs[id] = npc;
            }
            else
            {
                RemoveNpc(id);
            }
            _staleNpcs.Remove(id);
        }
        if (npc is not null && now < npc.AvailableUntil)
        {
            var repaired = RepairNpc(npc, now);
            if (repaired != npc)
            {
                if (!npc.Available)
                {
                    _savedNpcs.TryAdd(id, npc);
                }
                SetNpc(repaired);
                _dirtyNpcs.Add(id);
                owner.ObjectsChanged();
            }
            return repaired;
        }
        return null;
    }

    private LiveCombatNpc RepairNpc(LiveCombatNpc npc, long now)
    {
        var energy = NpcRepairRules.IsDue(npc.RepairState.ShieldReadyAt, npc.RepairState.ArmorReadyAt, now)
            ? owner.Economy.Peek<WorldNpcEnergy>(npc.Id)
            : null;
        var result = NpcRepairRules.Advance(
            npc.RepairProfile,
            npc.RepairState,
            npc.Health,
            npc.Available,
            now,
            Draw,
            NpcCapacitorRules.RepairLevel(npc.Attributes, energy?.RepairState(), now)
        );
        return result.Health == npc.Health && result.State == npc.RepairState
            ? npc
            : npc with
            {
                Health = result.Health,
                RepairState = result.State,
            };
    }

    private T Loading<T>(Func<T> load)
    {
        _internal++;
        try
        {
            return load();
        }
        finally
        {
            _internal--;
        }
    }

    internal void BeforeSql(string sql, bool readsResidentNpcTimer = false)
    {
        if (
            _internal != 0
            || _dirtyShips.Count
                + _dirtyNpcs.Count
                + _dirtyAggressions.Count
                + _dirtyPositions.Count
                + _dirtyDrones.Count
                + _dirtyDroneCombatTriggers.Count
                + _droneTimers.Count
                + _droneEngagements.Count
                + _droneHostilities.Count
                == 0
        )
        {
            return;
        }
        bool read = sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase);
        string[] combatTables =
        [
            "WorldItem",
            "WorldPosition",
            "WorldShipEnergy",
            "WorldShipHealth",
            "WorldWeaponCooldown",
            "WorldArmorRepair",
            "WorldNpc",
            "WorldCombatDamage",
            "WorldNpcAggression",
            "WorldDrone",
            "WorldDroneCombatTriggers",
        ];
        if (
            !read
            || combatTables.Any(table => SqlTableReferences.Contains(sql, table))
            || !readsResidentNpcTimer
                && new[] { "WorldCrimewatch", "WorldPilotHostility", "WorldEngagement", "WorldLogoff" }.Any(table =>
                    sql.Contains(table, StringComparison.Ordinal)
                )
        )
        {
            Flush();
        }
    }

    internal void Flush(TransactionParticipants? participants = null, bool retainPositions = false, WorldDbContext? target = null)
    {
        if (target?.EconomicProjection.Residents.Contains(this) == true)
        {
            return;
        }
        if (target is null && systemId is null && owner.CurrentSystem is null && _internal == 0)
        {
            owner.ProjectSystems(participants);
        }
        if (
            _internal != 0
            || _dirtyShips.Count
                + _dirtyNpcs.Count
                + _dirtyAggressions.Count
                + _dirtyPositions.Count
                + _dirtyDrones.Count
                + _dirtyDroneCombatTriggers.Count
                + _droneTimers.Count
                + _droneEngagements.Count
                + _droneHostilities.Count
                == 0
        )
        {
            return;
        }
        _internal++;
        try
        {
            var checkpoint = CaptureOwnCheckpoint(participants);
            if (retainPositions)
            {
                checkpoint = checkpoint with { Positions = [] };
            }
            if (
                checkpoint.Ships.Count
                    + checkpoint.Npcs.Count
                    + checkpoint.Positions.Count
                    + checkpoint.Drones.Count
                    + checkpoint.Aggressions.Count
                    + checkpoint.DroneTimers.Count
                    + checkpoint.DroneEngagements.Count
                    + checkpoint.DroneHostilities.Count
                    + checkpoint.DroneTriggers.Count
                == 0
            )
            {
                return;
            }
            using WorldDbContext world =
                target?.ProjectionContext() ?? new(database.Path) { IsResidentProjection = true, SynchronizesEconomicProjection = true };
            using var timing = SessionLatency.Measure(SessionLatencyPhase.Projection);
            checkpoint.Apply(world);
            if (target is not null)
            {
                target.EconomicProjection.AddResident(this, () => AcceptProjection(checkpoint));
                return;
            }
            AcceptProjection(checkpoint);
        }
        finally
        {
            _internal--;
        }
    }

    private void AcceptProjection(CombatCheckpoint checkpoint)
    {
        foreach (var change in checkpoint.Ships)
        {
            AcceptShipProjection(change.After);
        }
        foreach (var change in checkpoint.Npcs)
        {
            _savedNpcs[change.After.Id] = change.After;
            _dirtyNpcs.Remove(change.After.Id);
        }
        foreach (var position in checkpoint.Positions)
        {
            _savedPositions[position.ShipId] = _positions[position.ShipId];
            _dirtyPositions.Remove(position.ShipId);
        }
        _dirtyDrones.ExceptWith(checkpoint.Drones.Select(d => d.Contact.Id));
        _dirtyDroneCombatTriggers.ExceptWith(checkpoint.DroneTriggers.Select(t => t.ShipId));
        _dirtyAggressions.ExceptWith(checkpoint.Aggressions.Select(a => a.NpcId));
        foreach (var timer in checkpoint.DroneTimers)
        {
            _droneTimers.Remove(timer.PilotId);
            foreach (long ship in _dronePlayers.Where(p => p.Value?.PilotId == timer.PilotId).Select(p => p.Key).ToArray())
            {
                _dronePlayers.Remove(ship);
            }
        }
        foreach (var engagement in checkpoint.DroneEngagements)
        {
            _droneEngagements.Remove((engagement.LowerPilotId, engagement.HigherPilotId));
        }
        foreach (var hostility in checkpoint.DroneHostilities)
        {
            _droneHostilities.Remove((hostility.SourceShipId, hostility.TargetShipId));
            _residentAttackers.GetValueOrDefault(hostility.TargetShipId)?.Remove(hostility.SourceShipId);
            _droneAttackers.Remove(hostility.TargetShipId);
        }
    }

    internal void Observe(IReadOnlyCollection<CombatRowChange> changes)
    {
        if (_internal != 0)
        {
            return;
        }
        if (changes.Any(IsPublicAsteroidChange))
        {
            ObserveAsteroidPopulation(changes);
        }
        ObserveDronePlayers(changes);
        if (
            changes.Any(c =>
                c.Table
                    is "WorldDrone"
                        or "WorldDroneElectronicWarfare"
                        or "WorldDroneSettings"
                        or "WorldFitRevision"
                        or "WorldPilot"
                        or "WorldShip"
                        or "WorldItem"
            )
        )
        {
            ObserveDrones(changes);
        }
        bool membershipChanged = changes.Any(c => c.Table == "WorldPositionMembership");
        foreach (var change in changes)
        {
            switch (change.Table)
            {
                case "WorldDroneCombatTriggers":
                    _droneCombatTriggers.Remove(change.Id);
                    break;
                case "schema":
                    _droneControllers = null;
                    Clear();
                    break;
                case "WorldFitRevision":
                    InvalidateShipFit(change.Id);
                    break;
                case "AbyssalEnvironment":
                    if (owner.Economy.Peek<Eden.Data.World.Exploration.SavedAbyssalRun>(change.Id) is { } run)
                    {
                        foreach (
                            var npc in _npcs.Values.Where(n => n.EncounterId == run.Id && n.AnchorKind == NpcAnchorKind.Abyssal).ToArray()
                        )
                        {
                            SetNpc(RefreshAbyssalNpc(npc, run));
                            _effectiveNpcs.Remove(npc.Id);
                        }
                    }
                    break;
                case "WorldVacantShip":
                    if (owner.Economy.IsVacantShip(change.Id))
                    {
                        ForgetVacantPilotMotion(change.Id);
                    }
                    if (change.System is int vacancySystem)
                    {
                        _vacantShips.Remove(vacancySystem);
                    }
                    else
                    {
                        _vacantShips.Clear();
                    }
                    break;
                case "WorldShip":
                    InvalidateVacantShip(change.Id);
                    goto case "WorldPilot";
                case "WorldPilot":
                    _acquisitionShips.Clear();
                    _acquisitions.Clear();
                    break;
                case "WorldPosition":
                    InvalidateVacantShip(change.Id);
                    if (change.Resident || owner.Economy.IsLoaded)
                    {
                        ObserveEconomicPosition(change.Id);
                        break;
                    }
                    if (membershipChanged && _shipPilots.TryGetValue(change.Id, out long movedPilot))
                    {
                        _staleShips.Add(movedPilot);
                    }
                    _positions.Remove(change.Id);
                    _savedPositions.Remove(change.Id);
                    // Docking/transfer committed the authoritative membership transition.
                    // Its evicted position must not remain in the next checkpoint's dirty set.
                    _dirtyPositions.Remove(change.Id);
                    _acquisitionShips.Clear();
                    _acquisitions.Clear();
                    break;
                case "WorldShipHealth":
                case "WorldShipEnergy":
                    if (_shipPilots.TryGetValue(change.Id, out long pilot))
                    {
                        _staleShips.Add(pilot);
                    }
                    break;
                case "WorldWeaponCooldown":
                case "WorldArmorRepair":
                    if (_itemPilots.TryGetValue(change.Id, out long itemPilot))
                    {
                        _staleShips.Add(itemPilot);
                    }
                    break;
                case "WorldItem":
                    // INSERT OR REPLACE can omit SQLite's old-row delete callback.
                    // Invalidate the previous mapped owner's profile on the new row too.
                    if (!change.Resident && _itemPilots.TryGetValue(change.Id, out long previousPilot))
                    {
                        InvalidateShipFit(previousPilot);
                    }
                    break;
                case "WorldWeaponLink":
                    if (_itemPilots.TryGetValue(change.Id, out long groupedPilot))
                    {
                        InvalidateShipFit(groupedPilot);
                    }
                    break;
                case "WorldNpcEncounter":
                case "WorldNpcMiningOperation":
                    ObserveEncounterPopulation(change.Id, change.Table, change.Resident);
                    break;
                case "WorldMiningSite" when change.System is int miningSystem && IncursionStore.IsPopulationSystem(miningSystem):
                    InvalidatePopulationDeadline(miningSystem, "Incursion ice field");
                    break;
                case "WorldNpcStanding":
                    InvalidatePopulationDeadlines("standings");
                    break;
                case "WorldNpcMiningMember":
                    ObserveNpcPopulation(change.Id, change.Table, change.Resident);
                    _contactEpoch++;
                    if (_npcs.ContainsKey(change.Id))
                    {
                        _staleNpcs.Add(change.Id);
                    }
                    break;
                case "WorldNpc":
                    ObserveNpcPopulation(change.Id, change.Table, change.Resident, change.KeepNpcPopulationDeadline);
                    _effectiveNpcs.Remove(change.Id);
                    _acquisitions.Clear();
                    _contactEpoch++;
                    if (change.System is not null)
                    {
                        // Retirement discards unfinished NPC damage and aggression from the encounter being removed.
                        _dirtyNpcs.Remove(change.Id);
                        _dirtyAggressions.Remove(change.Id);
                        _aggressions?.Remove(change.Id);
                        RemoveNpc(change.Id);
                        break;
                    }
                    if (_npcs.ContainsKey(change.Id))
                    {
                        if (
                            owner.HasPersistenceOwnership
                            && owner.Economy.IsLoaded
                            && !_dirtyNpcs.Contains(change.Id)
                            && !owner.Economy.NpcAvailable(change.Id)
                        )
                        {
                            RemoveNpc(change.Id);
                        }
                        else
                        {
                            _staleNpcs.Add(change.Id);
                        }
                    }
                    break;
                case "WorldNpcAggression":
                    _acquisitions.Clear();
                    _contactEpoch++;
                    if (owner.Economy.IsLoaded)
                    {
                        if (_aggressions is not null && !_dirtyAggressions.Contains(change.Id))
                        {
                            if (owner.Economy.Peek<NpcAggression>(change.Id) is { } saved)
                            {
                                _aggressions[change.Id] = new(
                                    saved.NpcId,
                                    saved.TargetShipId,
                                    saved.ReadyAt,
                                    saved.MissileReadyAt,
                                    saved.LastShotAt,
                                    saved.LastTargetId,
                                    saved.SustainedCycles
                                );
                            }
                            else
                            {
                                _aggressions.Remove(change.Id);
                            }
                        }
                    }
                    else
                    {
                        RefreshAggression();
                    }
                    break;
                case "WorldNpcEwar":
                    _contactEpoch++;
                    break;
                case "WorldPlayerEwar":
                    _staleNpcs.UnionWith(_npcs.Keys);
                    goto case "WorldTackle";
                case "SavedWebification":
                    if (_npcs.ContainsKey(change.Id))
                    {
                        _staleNpcs.Add(change.Id);
                    }
                    goto case "WorldTackle";
                case "WorldTackle":
                    _effectiveNpcs.Clear();
                    _contactEpoch++;
                    break;
                case "WorldCombatDamage":
                    if (change.Resident)
                    {
                        if (_npcs.ContainsKey(change.Id) && !_dirtyNpcs.Contains(change.Id))
                        {
                            _staleNpcs.Add(change.Id);
                        }
                        if (_shipPilots.TryGetValue(change.Id, out long victim) && !_dirtyShips.Contains(victim))
                        {
                            _staleShips.Add(victim);
                        }
                    }
                    else
                    {
                        _staleNpcs.UnionWith(_npcs.Keys);
                        _staleShips.UnionWith(_ships.Keys);
                    }
                    break;
            }
        }
    }

    private void InvalidateShipFit(long pilot)
    {
        if (_dirtyShips.Contains(pilot))
        {
            // Checkpoint and participant imports need both snapshots until the delta commits.
            _staleShipFits.Add(pilot);
            return;
        }
        EvictShip(pilot);
    }

    private void EvictShip(long pilot)
    {
        _ships.Remove(pilot);
        _savedShips.Remove(pilot);
        _staleShips.Remove(pilot);
        _staleShipFits.Remove(pilot);
    }

    private void AcceptShipProjection(LiveCombatShip ship)
    {
        long pilot = ship.PilotId;
        _dirtyShips.Remove(pilot);
        if (_staleShipFits.Contains(pilot))
        {
            EvictShip(pilot);
        }
        else
        {
            _savedShips[pilot] = ship;
        }
    }

    internal void Clear(bool retainPositions = false)
    {
        if (systemId is null && owner.CurrentSystem is null)
        {
            owner.ClearSystems();
        }
        Flush(retainPositions: retainPositions);
        ResetDetails(retainPositions);
    }

    internal bool ClearResident(bool retainPositions)
    {
        if (owner.SqlConnections != 0 || owner.Economy.HasActiveAction)
        {
            return false;
        }
        var checkpoint = CaptureOwnCheckpoint(null);
        if (checkpoint.HasChanges && !owner.Economy.IsLoaded)
        {
            return false;
        }
        PublishResident(checkpoint);
        ResetDetails(retainPositions);
        return true;
    }

    private void PublishResident(CombatCheckpoint checkpoint)
    {
        _internal++;
        try
        {
            owner.Economy.PublishCombat(checkpoint);
        }
        finally
        {
            _internal--;
        }
    }

    private void ResetDetails(bool retainPositions)
    {
        ClearDrones();
        ClearDronePlayers();
        _droneCombatTriggers.Clear();
        _ships.Clear();
        _savedShips.Clear();
        _npcs.Clear();
        _savedNpcs.Clear();
        _staleShips.Clear();
        _staleShipFits.Clear();
        _staleNpcs.Clear();
        _itemPilots.Clear();
        _shipPilots.Clear();
        _aggressions = null;
        _guardGroups.Clear();
        _contacts.Clear();
        _npcSceneIndices.Clear();
        _acquisitions.Clear();
        ClearSimulation(retainPositions);
    }
}
