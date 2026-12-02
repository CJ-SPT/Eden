using System.Collections.Immutable;
using Eden.Data.World.Combat;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Structures;
using Eden.Gameplay.Targeting;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed class PilotStructureControlStore(
    WorldDatabase database,
    IPilotStructures structures,
    IStandupFighterFlight? fighters = null,
    TimeProvider? clock = null
) : IPilotStructureControl
{
    private LiveWorld Live =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Structure control requires the resident world.");

    public IStructureControlLease Acquire(long structureId, long pilotId, long sessionId)
    {
        var live = Live;
        using var ownership = live.EnterPersistence(nameof(Acquire));
        _ = structures.AuthorizeControl(pilotId, structureId);
        if (sessionId <= 0)
        {
            throw new InvalidDataException("An authenticated session is required to control a structure.");
        }
        if (live.StructureControllers.TryGetValue(structureId, out var previous))
        {
            if (previous.Token.PilotId == pilotId && previous.Token.SessionId == sessionId)
            {
                return previous;
            }
            throw new InvalidDataException("Another pilot is controlling this structure.");
        }
        var token = new StructureControlToken(structureId, pilotId, sessionId, Guid.NewGuid());
        var lease = new ResidentStructureControl(token, live, database.Path, fighters, clock ?? TimeProvider.System);
        fighters?.Assign(pilotId, structureId);
        live.StructureControllers[structureId] = lease;
        return lease;
    }

    public long? Pilot(long structureId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        if (!live.StructureControllers.TryGetValue(structureId, out var lease))
        {
            return null;
        }
        return lease.Token.PilotId;
    }

    public StructureSnapshot Require(StructureControlToken token)
    {
        var live = Live;
        using var ownership = live.EnterPersistence(nameof(Require));
        if (!live.StructureControllers.TryGetValue(token.StructureId, out var lease) || lease.Token != token)
        {
            throw new InvalidDataException("This structure control lease is no longer active.");
        }
        return structures.AuthorizeControl(token.PilotId, token.StructureId);
    }

    public bool IsActive(StructureControlToken token) =>
        LiveWorld.Find(database.Path)?.StructureControllers.GetValueOrDefault(token.StructureId)?.Token == token;
}

internal sealed class ResidentStructureControl(
    StructureControlToken token,
    LiveWorld owner,
    string path,
    IStandupFighterFlight? fighters,
    TimeProvider clock
) : IStructureControlLease
{
    private const int MaximumFighterReports = 256;
    private readonly Lock _gate = new();
    private readonly Queue<DroneHit> _fighterHits = new();
    public StructureControlToken Token { get; } = token;
    internal ImmutableDictionary<long, StructureTargetLock> Targets { get; set; } = ImmutableDictionary<long, StructureTargetLock>.Empty;
    internal ImmutableDictionary<long, StructureWeaponCycle> Weapons { get; set; } = ImmutableDictionary<long, StructureWeaponCycle>.Empty;
    internal long LockRevision { get; set; }

    internal void ReportFighterHit(DroneHit hit)
    {
        if (_fighterHits.Count == MaximumFighterReports)
        {
            _fighterHits.Dequeue();
        }
        _fighterHits.Enqueue(hit);
    }

    internal IReadOnlyList<DroneHit> TakeFighterHits()
    {
        var hits = _fighterHits.ToArray();
        _fighterHits.Clear();
        return hits;
    }

    internal T WithActive<T>(Func<T> action)
    {
        lock (_gate)
        {
            if (
                !ReferenceEquals(LiveWorld.Find(path), owner)
                || !owner.StructureControllers.TryGetValue(Token.StructureId, out var current)
                || !ReferenceEquals(current, this)
            )
            {
                throw new InvalidDataException("This structure control lease is no longer active.");
            }
            return action();
        }
    }

    public void Dispose()
    {
        // A connection may be disposed after its resident host, or after a new host has opened the same saved world.
        if (!ReferenceEquals(LiveWorld.Find(path), owner))
        {
            return;
        }
        using var ownership = owner.EnterPersistence(nameof(Dispose));
        lock (_gate)
        {
            if (!owner.StructureControllers.TryGetValue(Token.StructureId, out var lease) || !ReferenceEquals(lease, this))
            {
                return;
            }
            var electronic = Weapons
                .Values.Where(cycle =>
                    TackleDefinitions.StructureTackle(cycle.Effect) || StructureWeaponRules.IsElectronicWarfare(cycle.Effect)
                )
                .ToArray();
            if (electronic.Length > 0)
            {
                using var action = owner.Economy.Begin(new(ships: electronic.Select(cycle => cycle.TargetId)));
                foreach (var cycle in electronic)
                {
                    if (StructureWeaponRules.IsElectronicWarfare(cycle.Effect))
                    {
                        if (action.Set<WorldPlayerEwar>().Find(cycle.ModuleId, cycle.TargetId) is { } contact)
                        {
                            action.Remove(contact);
                        }
                    }
                    else if (action.Set<Eden.Data.World.Propulsion.WorldTackle>().Find(cycle.ModuleId) is { } row)
                    {
                        action.Remove(row);
                    }
                }
                action.Commit();
            }
            fighters?.Release(Token.PilotId, Token.StructureId, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            if (owner.StructureControllers.TryRemove(KeyValuePair.Create(Token.StructureId, this)))
            {
                if (owner.TargetLocks is IPilotLockBreaks breaks)
                {
                    breaks.BreakOutgoing(Token.StructureId);
                }
                else
                {
                    foreach (long target in Targets.Keys)
                    {
                        owner.TargetLocks?.Remove(Token.StructureId, target);
                    }
                }
                Targets = ImmutableDictionary<long, StructureTargetLock>.Empty;
                Weapons = ImmutableDictionary<long, StructureWeaponCycle>.Empty;
            }
        }
    }
}
