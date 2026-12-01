using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Drones;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat;
using Eden.World.Combat.Npcs;
using Eden.World.Exploration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Structures;

namespace Eden.World.Drones;

internal sealed partial class PilotDroneStore
{
    public IReadOnlyList<FighterPrimaryActivation> OrderAttack(
        StructureControlToken token,
        IReadOnlyList<long> squadrons,
        long? targetId,
        long now
    )
    {
        ValidateFighterSelection(squadrons);
        return WithStandupLease(
            token,
            () =>
            {
                if (targetId is long locked)
                {
                    structureTargeting.RequireLocked(token, locked);
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                using var transaction = BeginStandupAction(token, now, targetId);
                var world = transaction.World;
                var source = RequireStandupHost(world, catalog, token, targetId is not null);
                var pilot = world.Pilots.Find(token.PilotId)!;
                var target = targetId is long id
                    ? ResolveFighterAbilityTarget(world, catalog, pilot, id, source.SystemId, now, source)
                    : null;
                var origin = StructureCombatTargets.Position(source);
                List<FighterPrimaryActivation> activations = [];
                foreach (long squadron in squadrons)
                {
                    var row = RequireFighterSquadron(world, pilot.Id, source.Id, source.CorporationId, source.SystemId, origin, squadron);
                    var contact = Contact(world, catalog, row, now);
                    if (
                        row.Activity == DroneActivity.ReturningToBay
                        || target is not null
                            && (
                                target.Companion is not null && !contact.Profile.SpaceSuperiority
                                || contact.Profile.Utility is not null && target.Player is null && target.Npc is null
                                || !PlayerEwarRules.CanTarget(PlayerEwarStore.Active(world, row.ItemId), target.Id)
                            )
                    )
                    {
                        throw new InvalidDataException("The selected Standup squadron cannot use that attack order.");
                    }
                    CancelWork(world, row, preserveTackle: true);
                    row.Activity = target is null ? DroneActivity.Idle : DroneActivity.Fighting;
                    row.TargetId = target?.Id ?? source.Id;
                    row.CommandedAt = now;
                    row.Orbiting = false;
                    if (target is not null)
                    {
                        activations.Add(new(squadron, checked((int)Math.Ceiling(contact.Profile.CycleMilliseconds))));
                    }
                }
                transaction.Commit();
                return activations;
            }
        );
    }

    public void SetSecondaryAbility(
        StructureControlToken token,
        IReadOnlyList<long> squadrons,
        long? targetId,
        long now,
        SpacePosition? point = null
    )
    {
        ValidateFighterSelection(squadrons);
        WithStandupLease(
            token,
            () =>
            {
                if (targetId is long locked)
                {
                    structureTargeting.RequireLocked(token, locked);
                }
                using CatalogDbContext catalog = new(database.CatalogPath);
                using var transaction = BeginStandupAction(token, now, targetId);
                var world = transaction.World;
                var source = RequireStandupHost(world, catalog, token, targetId is not null || point is not null);
                SetSecondaryAbility(
                    world,
                    catalog,
                    world.Pilots.Find(token.PilotId)!,
                    source.Id,
                    source.CorporationId,
                    source.SystemId,
                    StructureCombatTargets.Position(source),
                    squadrons,
                    targetId,
                    now,
                    point,
                    source
                );
                transaction.Commit();
                return true;
            }
        );
    }

    public void AdvanceCombat(long now)
    {
        if (LiveWorld.Find(database.Path) is not { StructureControllers.IsEmpty: false } live)
        {
            return;
        }
        using var ownership = live.EnterPersistence(nameof(AdvanceCombat));
        var leases = live.Economy.Inspect(world =>
            live.StructureControllers.Values.Where(lease =>
                    world
                        .Filter<WorldDrone>(row =>
                            row.ControllerShipId == lease.Token.StructureId
                            && row.PilotId == lease.Token.PilotId
                            && row.SystemId != null
                            && row.Activity != DroneActivity.ReturningToBay
                        )
                        .Any()
                )
                .Select(lease => lease.Token)
                .OrderBy(token => token.StructureId)
                .ToArray()
        );
        foreach (var token in leases)
        {
            if (!live.StructureControllers.TryGetValue(token.StructureId, out var lease) || lease.Token != token)
            {
                continue;
            }
            lease.WithActive(() =>
            {
                StructureTargetingState targets;
                try
                {
                    targets = structureTargeting.Read(token);
                }
                catch (InvalidDataException)
                {
                    lease.Dispose();
                    return false;
                }
                var locks = targets.Targets.Where(target => target.Locked).Select(target => target.TargetId).ToHashSet();
                var settled = SettleAdvance(
                    token.PilotId,
                    now,
                    unchecked((int)(now / TimeSpan.TicksPerSecond)),
                    standup: token,
                    structureLocks: locks
                );
                foreach (var hit in settled.Hits)
                {
                    lease.ReportFighterHit(hit);
                }
                return true;
            });
        }
    }

    public IReadOnlyList<DroneHit> TakeHits(StructureControlToken token)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return [];
        }
        using var ownership = live.EnterPersistence(nameof(TakeHits));
        return live.StructureControllers.TryGetValue(token.StructureId, out var lease) && lease.Token == token
            ? lease.WithActive(lease.TakeFighterHits)
            : [];
    }

    private void ReportStandupHit(WorldAction world, SavedStructure source, long pilotId, DroneHit hit)
    {
        var live = LiveWorld.Find(database.Path);
        if (live?.StructureControllers.TryGetValue(source.Id, out var lease) == true && lease.Token.PilotId == pilotId)
        {
            world.AfterCommit(() => lease.ReportFighterHit(hit));
        }
    }

    private T WithStandupLease<T>(StructureControlToken token, Func<T> action)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Standup fighters require the resident world.");
        using var ownership = live.EnterPersistence(nameof(WithStandupLease));
        if (!live.StructureControllers.TryGetValue(token.StructureId, out var lease) || lease.Token != token)
        {
            throw new InvalidDataException("This structure control lease is no longer active.");
        }
        return lease.WithActive(action);
    }

    private WorldActionScope BeginStandupAction(StructureControlToken token, long now, long? target) =>
        new(database, select: world => AdvanceParticipants(world, token.PilotId, now, target is long id ? [id] : [], token.StructureId));

    private static SavedStructure RequireStandupHost(WorldAction world, CatalogDbContext catalog, StructureControlToken token, bool attack)
    {
        var source = world.Set<SavedStructure>().Find(token.StructureId);
        var ship = world.Pilots.Find(token.PilotId)?.ActiveShip;
        if (
            source is null
            || ship?.StructureId != source.Id
            || ship.Position is not null
            || !PilotStructureStore.CanControl(world, catalog, source, token.PilotId)
            || catalog.FittingAttributes(source.TypeId).GetValueOrDefault(DogmaAttributeId.FighterTubes) <= 0
            || attack && !StructureTargetingRules.Active(source.HasCore, source.State)
        )
        {
            throw new InvalidDataException("The structure cannot operate those Standup fighters.");
        }
        return source;
    }

    private static void CheckStandupTarget(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure source,
        FighterAbilityTarget target,
        long now
    )
    {
        if (world.TetherProtected(target.Id, now))
        {
            throw new InvalidDataException("The target is protected by a structure tether.");
        }
        var (type, kind) = target switch
        {
            { Companion: { } drone } => (drone.Contact.Profile.TypeId, StructureTargetKind.Drone),
            { Npc: { } npc } => (npc.TypeId, StructureTargetKind.Npc),
            { Structure: { } structure } => (structure.TypeId, StructureTargetKind.Structure),
            _ => (target.Player!.ActiveShip.TypeId, StructureTargetKind.Pilot),
        };
        _ = PilotStructureWeaponStore.CheckTarget(
            world,
            catalog,
            source,
            new(target.Id, type, kind, target.Position, target.Velocity, target.Radius, 0),
            now
        );
    }

    internal static void StandupAggression(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot gunner,
        SavedStructure source,
        long target,
        Pilot? victim,
        WorldNpc? npc,
        long now,
        long end
    )
    {
        StructureCombatTargets.Record(world, source.Id, target, now, end);
        if (npc is not null)
        {
            CombatAnomalyStore.SleeperAggressed(world, catalog, npc, now);
            CrimewatchPersistence.Npc(world, gunner.Id, source.SystemId, end);
            return;
        }
        var timers = CrimewatchPersistence.State(world, gunner.Id);
        timers.SystemId = source.SystemId;
        timers.Apply(CrimewatchRules.Player(timers.Timers(), end, CrimewatchFlag.None, true, now));
        if (victim is not null)
        {
            StructureCombatTargets.Record(world, source.Id, victim.ActiveShipId, now, end);
            CrimewatchPersistence.PlayerImpact(world, gunner.Id, victim.Id, source.SystemId, now);
        }
    }

    private static CombatDamageSettlement ApplyFighterNpcDamage(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot pilot,
        WorldNpc npc,
        IReadOnlyDictionary<DogmaAttributeId, double> attributes,
        DamageVector damage,
        long now,
        int weapon,
        SavedStructure? source
    ) =>
        NpcDamagePersistence.Apply(
            world,
            catalog,
            npc,
            pilot,
            source?.Id ?? pilot.ActiveShipId,
            attributes,
            damage,
            now,
            weapon,
            sourceParty: source is null ? null : FighterAttacker(world, pilot, weapon, source)
        );

    internal static void StopStandupCombat(WorldAction world, WorldDrone row)
    {
        CancelWork(world, row);
        var work = ReadWork(row);
        if (work.FighterSalvo is { StartedAt: > 0 } salvo)
        {
            WriteWork(row, work with { FighterSalvo = salvo with { StartedAt = 0 } });
        }
    }
}
