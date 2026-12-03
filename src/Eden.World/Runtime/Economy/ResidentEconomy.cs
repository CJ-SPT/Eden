using System.Collections.Concurrent;
using System.Globalization;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Corporations;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Market;
using Eden.World.Runtime.Combat;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Runtime.Economy;

internal sealed record EconomySequence(string Name, long Value);

internal sealed record EconomyStructure(long Id, int SystemId, int TypeId, Eden.Gameplay.Structures.StructureState State);

internal sealed record EconomyCheckpoint(IReadOnlyList<IEconomyProjection> Tables, IReadOnlyList<EconomySequence> Sequences)
{
    internal int Count => Tables.Sum(t => t.Count) + Sequences.Count;

    internal void Apply(WorldDbContext world, WorldProjectionMetrics? metrics = null)
    {
        world.Database.ExecuteSqlRaw("PRAGMA defer_foreign_keys=ON");
        foreach (var table in Tables)
        {
            using var measurement = metrics?.Measure(table.Table, table.Count);
            table.Apply(world);
        }
        using var sequenceMeasurement = metrics?.Measure("sqlite_sequence", Sequences.Count);
        foreach (var sequence in Sequences)
        {
            world.Database.ExecuteSql($"UPDATE sqlite_sequence SET seq=MAX(seq,{sequence.Value}) WHERE name={sequence.Name}");
            world.Database.ExecuteSql(
                $"""
                INSERT INTO sqlite_sequence(name,seq) SELECT {sequence.Name},{sequence.Value}
                WHERE NOT EXISTS(SELECT 1 FROM sqlite_sequence WHERE name={sequence.Name})
                """
            );
        }
    }
}

// One authority shared by human commands and autonomous jobs. Published snapshots
// never escape as mutable entities; transaction views own their private materializations.
internal sealed partial class ResidentEconomy
{
    private const int ProjectionBatchSize = 128;
    private readonly LiveWorld? _live;
    private readonly WorldDatabase? _source;
    private LiveWorld _owner => _live ?? throw new InvalidOperationException("The fitting preview has no live world.");
    private WorldDatabase _database => _source ?? throw new InvalidOperationException("The fitting preview has no saved world.");
    private readonly Dictionary<Type, IEconomyTable> _tables = [];
    private readonly ConcurrentDictionary<string, long> _sequences = new(StringComparer.Ordinal);
    private readonly HashSet<string> _dirtySequences = [];
    private readonly Dictionary<long, EconomyStructure> _structures = [];
    private readonly HashSet<long> _cloaked = [];

    internal EconomyStructure? Structure(long id) => _structures.GetValueOrDefault(id);

    private void StructureChanged(EconomySavedStructure? before, EconomySavedStructure? after)
    {
        if (before?.State != after?.State || before?.CorporationId != after?.CorporationId)
        {
            RefreshIndustryFacilities();
        }
        if (after is not null)
        {
            _structures[after.Id] = new(after.Id, after.SystemId, after.TypeId, after.State);
        }
        else if (before is not null)
        {
            _structures.Remove(before.Id);
        }
    }

    internal bool Cloaked(long ship) => _cloaked.Contains(ship);

    private void SpatialNavigationChanged(EconomySpatialNavigationState? before, EconomySpatialNavigationState? after)
    {
        if (after is { CloakModuleId: not 0 })
        {
            _cloaked.Add(after.ShipId);
        }
        else if (before is not null)
        {
            _cloaked.Remove(before.ShipId);
        }
    }

    private readonly Dictionary<int, InstitutionalPreparation> _prepared = [];
    private readonly SortedSet<(long Expires, long Id)> _openOrders = [];
    private readonly SortedSet<long> _openSellOrders = [];
    private readonly ConcurrentDictionary<long, long> _marketHeads = [];
    private long _marketEventRevision;
    private int _openUpwellOrders;
    internal bool HasUpwellMarketOrders => Volatile.Read(ref _openUpwellOrders) > 0;
    internal long NextExpiry => _openOrders.Count == 0 ? long.MaxValue : _openOrders.Min.Expires;

    private EconomyTable<SavedPersonalOrder, EconomySavedPersonalOrder> PersonalBook =>
        (EconomyTable<SavedPersonalOrder, EconomySavedPersonalOrder>)_tables[typeof(SavedPersonalOrder)];

    internal IReadOnlyCollection<EconomyKey> NpcMarketOrders(NpcMarketAssortment assortment) =>
        ((EconomyTable<NpcMarketOrder, EconomyNpcMarketOrder>)_tables[typeof(NpcMarketOrder)]).Indexed(
            nameof(NpcMarketAssortment),
            assortment
        );

    private void OrderChanged(EconomySavedPersonalOrder? before, EconomySavedPersonalOrder? after)
    {
        static bool Upwell(EconomySavedPersonalOrder? row) =>
            row
                is {
                    Status: Eden.Gameplay.Market.PersonalOrderStatus.Open,
                    StationId: >= Eden.Gameplay.Structures.StructureRules.FirstStructureId
                };
        if (Upwell(before) != Upwell(after))
        {
            Interlocked.Add(ref _openUpwellOrders, Upwell(after) ? 1 : -1);
        }
        bool wasAsk = before is { Status: Eden.Gameplay.Market.PersonalOrderStatus.Open, Bid: false, Remaining: > 0 } && !Upwell(before);
        bool isAsk = after is { Status: Eden.Gameplay.Market.PersonalOrderStatus.Open, Bid: false, Remaining: > 0 } && !Upwell(after);
        if (wasAsk && !isAsk)
        {
            _openSellOrders.Remove(before!.Id);
        }
        else if (!wasAsk && isAsk)
        {
            _openSellOrders.Add(after!.Id);
        }
        if (before is not null && after is not null && before.Status == after.Status && before.Expires == after.Expires)
        {
            return;
        }
        if (before is { Status: Eden.Gameplay.Market.PersonalOrderStatus.Open })
        {
            _openOrders.Remove((before.Expires, before.Id));
        }
        if (after is { Status: Eden.Gameplay.Market.PersonalOrderStatus.Open })
        {
            _openOrders.Add((after.Expires, after.Id));
        }
    }

    // The demand worker reads this committed page while holding the shared owner, before opening its settlement transaction.
    internal IEnumerable<EconomySavedPersonalOrder> OpenSellOrdersAfter(long cursor, long now)
    {
        if (_openSellOrders.Count == 0 || cursor >= _openSellOrders.Max)
        {
            yield break;
        }
        foreach (long id in _openSellOrders.GetViewBetween(cursor + 1, long.MaxValue))
        {
            if (PersonalBook.Snapshot(new(id)) is { } order && order.Expires > now)
            {
                yield return order;
            }
        }
    }

    internal IEnumerable<long> DemandSellers(int station, int type, long now)
    {
        var atStation = PersonalBook.Indexed(nameof(SavedPersonalOrder.StationId), (long)station);
        var ofType = PersonalBook.Indexed(nameof(SavedPersonalOrder.TypeId), type);
        foreach (var key in atStation.Count <= ofType.Count ? atStation : ofType)
        {
            if (
                PersonalBook.Snapshot(key) is { Bid: false, Remaining: > 0, Status: Eden.Gameplay.Market.PersonalOrderStatus.Open } order
                && order.StationId == station
                && order.TypeId == type
                && order.Expires > now
            )
            {
                yield return order.PilotId;
            }
        }
    }

    private void MarketChangeChanged(EconomySavedMarketChange? before, EconomySavedMarketChange? after)
    {
        UpdateFeedHead<SavedMarketChange, EconomySavedMarketChange>(_marketHeads, before?.PilotId, before?.Id, after?.PilotId, after?.Id);
        if (after is not null)
        {
            // Some market events originate in another service, such as structure departure.
            Interlocked.Increment(ref _marketEventRevision);
        }
    }

    internal long MarketEventRevision => Interlocked.Read(ref _marketEventRevision);

    internal long MarketHead(long pilot) => _marketHeads.GetValueOrDefault(pilot);

    // Pilot IDs are positive. Corporation changes use the same indexed feed and cursor under the corporation's negative ID.
    internal static long CorporationMarketFeed(int corporationId) => -(long)corporationId;

    internal bool HasMarketChanges(long pilot, long cursor)
    {
        if (!_loaded || _active is not null || _owner.HasUnpublishedSqlChanges || cursor < MarketHead(pilot))
        {
            return true;
        }
        var affiliation = _owner.OwnerDirectory.Snapshot.Pilots.GetValueOrDefault(pilot);
        return affiliation is { CorporationId: >= CorporationRules.FirstCorporationId } member
            && cursor < MarketHead(CorporationMarketFeed(member.CorporationId));
    }

    internal int StructureSystemId(long id) =>
        _structures.TryGetValue(id, out var structure) ? structure.SystemId : throw new InvalidDataException("Unknown structure.");

    internal bool Prepared(InstitutionalPreparation value) => _prepared.GetValueOrDefault(value.StationId) == value;

    internal void Remember(IReadOnlyDictionary<int, InstitutionalPreparation> preparations)
    {
        foreach (var pair in preparations)
        {
            _prepared[pair.Key] = pair.Value;
        }
    }

    internal IReadOnlyDictionary<Type, IEconomyTable> Mappings => _tables;
    private volatile bool _loaded;
    internal bool IsLoaded => _loaded;

    internal bool HasActiveAction => _transaction;

    internal void PublishCombat(Eden.World.Runtime.Combat.CombatCheckpoint checkpoint)
    {
        if (!checkpoint.HasChanges)
        {
            return;
        }
        using var ownership = _owner.EnterPersistence("combat participant selection");
        using var action = Begin(new(systems: _owner.CombatSystems(checkpoint)));
        action.ImportCheckpoint(checkpoint);
        action.Commit();
    }

    internal void Warm()
    {
        using var action = Begin(TransactionParticipants.None);
        action.Commit();
    }

    private bool _projecting;
    internal bool IsProjecting => _projecting;

    internal T? Peek<T>(long id)
        where T : class => _tables.TryGetValue(typeof(T), out var table) && table is IEconomyPeek<T> typed ? typed.Peek(new(id)) : null;

    private bool _transaction;
    private EconomyTransaction? _active;

    internal T Inspect<T>(Func<WorldAction, T> read, TransactionParticipants? participants = null)
    {
        var scope = participants ?? TransactionParticipants.None;
        using var lease = _owner.EnterShared("resident inspection", scope);
        if (_active is not null)
        {
            return read(_active);
        }
        using var action = Begin(scope, inspect: true);
        return read(action);
    }

    internal T Read<T>(Func<WorldAction, T> read, TransactionParticipants? participants = null)
    {
        using var lease = _owner.EnterShared("resident economic read");
        if (_active is not null)
        {
            return read(_active);
        }
        using var action = Begin(participants ?? new TransactionParticipants());
        var result = read(action);
        action.Commit();
        return result;
    }

    private ResidentEconomy()
    {
        _combatReports = new(KillboardPilotKind);
        RegisterTables();
    }

    internal ResidentEconomy(LiveWorld owner, WorldDatabase database)
        : this()
    {
        _live = owner;
        _source = database;
    }

    internal static EconomyTransaction PreviewFit(CatalogDbContext catalog) =>
        new(new ResidentEconomy(), null, null, null, null, null, catalog);

    private void Register<TRow, TState>(EconomyTable<TRow, TState> table)
        where TRow : class
        where TState : class => _tables.Add(typeof(TRow), table);

    internal EconomySet<T> Open<T>(EconomyTransaction transaction)
        where T : class =>
        _tables.TryGetValue(typeof(T), out var table) && table is IEconomyTable<T> typed
            ? typed.Open(transaction)
            : throw new InvalidOperationException($"{typeof(T).Name} has no resident economic mapping.");

    internal EconomyTransaction Begin(TransactionParticipants? participants = null, bool inspect = false)
    {
        var lease = _owner.EnterShared("economic transaction");
        IDisposable? systems = null;
        try
        {
            if (_transaction || !inspect && (_owner.HasOpenSqlTransaction || _owner.HasUnpublishedSqlChanges))
            {
                throw new InvalidOperationException(
                    "Complete the current world transaction and close connections with pending changes before beginning a resident action."
                );
            }
            EnsureLoaded();
            if (participants is { Pilots.Count: > 0 })
            {
                participants = new(participants.Systems, participants.Pilots.Where(IsPilot), participants.Ships, participants.Resources);
                foreach (long pilot in participants.Pilots)
                {
                    TrackPilot(pilot);
                }
            }
            if (participants is not null)
            {
                var resolved = _owner.ParticipantSystems(participants);
                if (!ReferenceEquals(resolved, participants.Systems))
                {
                    participants = new(resolved, participants.Pilots, participants.Ships, participants.Resources);
                }
            }
            systems = _owner.EnterTransactionSystems(participants);
            _ = _owner.CapsuleerActivity.Read();
            _transaction = true;
            _active = new(this, _owner, _database, lease, systems, participants);
            _active.ImportCombat(participants);
            return _active;
        }
        catch
        {
            _active = null;
            _transaction = false;
            systems?.Dispose();
            lease.Dispose();
            throw;
        }
    }

    private void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }
        // The first image includes outstanding combat payments. This is hydration,
        // not a simulation path; subsequent economic actions use typed snapshots.
        _owner.ProjectSystems(null);
        _owner.ProjectShared(null);
        using WorldDbContext world = new(_database.Path) { IsResidentProjection = true };
        world.Database.OpenConnection();
        using (SessionPerformance.Phase("resident.projectionDependencies"))
        {
            LoadProjectionDependencies(world);
        }
        _structures.Clear();
        _cloaked.Clear();
        _sequences.Clear();
        _prepared.Clear();
        _openOrders.Clear();
        _openSellOrders.Clear();
        _activityRewardDeadlines.Clear();
        _missionExpiries.Clear();
        Volatile.Write(ref _earliestMissionExpiry, long.MaxValue);
        _probeDeadlines.Clear();
        Volatile.Write(ref _earliestProbeDeadline, long.MaxValue);
        _researchInvitations.Clear();
        Volatile.Write(ref _earliestResearchInvitation, long.MaxValue);
        FullyReservedTrafficPools.Clear();
        ClearTimedModules();
        ClearCommandBursts();
        ClearCombatBoosters();
        ClearCombatIndexes();
        _areaWeaponSystems.Clear();
        _marketHeads.Clear();
        _mailHeads.Clear();
        _listHeads.Clear();
        _industryMapHistory.Clear();
        _industryCosts.Clear();
        _industryMapCosts.Clear();
        Volatile.Write(ref _industryCostDeadline, long.MaxValue);
        _sovereigntyOwnershipChanges = null;
        foreach (var table in _tables.Values)
        {
            using var phase = SessionPerformance.Phase($"resident.load.{table.Name}");
            table.Load(world);
        }
        using var command = world.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT name,seq FROM sqlite_sequence";
        SessionPerformance.DatabaseCommand(command.CommandText);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            _sequences[reader.GetString(0)] = reader.GetInt64(1);
        }
        ReindexLoadedTimedModules();
        ReindexLoadedCombatBoosters();
        LoadTetherAvailability();
        _loaded = true;
    }

    internal bool ActiveShip(long pilot, long ship)
    {
        using var lease = _owner.EnterShared("resident ship membership");
        EnsureLoaded();
        return Peek<Eden.Data.World.Characters.Pilot>(pilot)?.ActiveShipId == ship;
    }

    internal long? ActivePilot(long ship)
    {
        var table = (EconomyTable<Eden.Data.World.Characters.Pilot, EconomyPilot>)_tables[typeof(Eden.Data.World.Characters.Pilot)];
        return table.Indexed(nameof(EconomyPilot.ActiveShipId), ship).Select(key => (long?)key.Id).SingleOrDefault();
    }

    internal (int Corporation, int? Alliance) CorporationAffiliation(long pilot)
    {
        var table = (EconomyTable<Eden.Data.World.Characters.Pilot, EconomyPilot>)_tables[typeof(Eden.Data.World.Characters.Pilot)];
        int corporation = table.Snapshot(new(pilot))?.CorporationId ?? 0;
        return (corporation, Peek<Eden.Data.World.Alliances.SavedAllianceMember>(corporation)?.AllianceId);
    }

    internal bool IsPilot(long id) => _pilotIdentities.ContainsKey(id);

    internal void TrackPilot(long id)
    {
        var pilots = (EconomyTable<Eden.Data.World.Characters.Pilot, EconomyPilot>)_tables[typeof(Eden.Data.World.Characters.Pilot)];
        var ships = (EconomyTable<Ship, EconomyShip>)_tables[typeof(Ship)];
        if (pilots.Snapshot(new(id)) is not { } pilot || ships.Snapshot(new(pilot.ActiveShipId)) is not { } ship)
        {
            return;
        }
        int system =
            Peek<Eden.Data.World.Docking.FlightPosition>(ship.Id)?.SystemId
            ?? (ship.StructureId is long structure ? _structures.GetValueOrDefault(structure)?.SystemId ?? 0 : 0);
        if (system == 0)
        {
            system = _database.Catalog.FindStation(ship.StationId)?.SolarSystemId ?? 0;
        }
        if (system != 0)
        {
            _owner.TrackShip(ship.Id, system, id);
        }
    }

    internal long Sequence(string name) => _sequences.GetValueOrDefault(name);

    internal void Committed(
        IReadOnlyDictionary<string, long> sequences,
        IReadOnlyCollection<CombatRowChange> changes,
        TransactionParticipants? participants,
        IReadOnlyList<long> pilots,
        IReadOnlyList<MarketLocation> marketLocations
    )
    {
        InvalidateFits(changes);
        ObserveTetherAvailability(changes, resident: true);
        ReindexTimedModules(changes);
        ReindexCombatBoosters(changes);
        foreach (var sequence in sequences)
        {
            _sequences[sequence.Key] = sequence.Value;
            _dirtySequences.Add(sequence.Key);
        }
        if (changes.Count != 0 || sequences.Count != 0)
        {
            _owner.EconomicObjectsChanged();
            foreach (long pilot in pilots)
            {
                TrackPilot(pilot);
                _owner.CombatForKnownPilot(pilot)?.ObserveEconomicItems(changes, id => Peek<OwnedItem>(id));
            }
            _owner.PublishEconomic(changes, participants, marketLocations);
        }
    }

    internal void End()
    {
        _active = null;
        _transaction = false;
    }

    internal bool ReferencesDirty(string sql)
    {
        if (!_loaded)
        {
            return false;
        }
        bool schema =
            sql.TrimStart().StartsWith("CREATE ", StringComparison.OrdinalIgnoreCase)
            || sql.TrimStart().StartsWith("DROP ", StringComparison.OrdinalIgnoreCase)
            || sql.TrimStart().StartsWith("ALTER ", StringComparison.OrdinalIgnoreCase);
        return (schema || sql.Contains("sqlite_sequence", StringComparison.Ordinal))
                && (_dirtySequences.Count != 0 || _tables.Values.Any(table => table.HasChanges))
            || _tables.Values.Any(table => table.HasChanges && SqlTableReferences.Contains(sql, table.Name));
    }

    internal EconomyCheckpoint Capture() =>
        new(
            _tables.Values.Select(t => t.Capture()).Where(t => t.Count != 0).ToArray(),
            _dirtySequences.Select(name => new EconomySequence(name, _sequences[name])).ToArray()
        );

    internal void Flush() => FlushTables(_tables.Values.Select(table => table.Name));

    internal void FlushTables(IEnumerable<string> names)
    {
        if (!_loaded || _projecting)
        {
            return;
        }
        if (_transaction)
        {
            throw new InvalidOperationException("SQL cannot observe a speculative economic transaction.");
        }
        var selected = ProjectionTables(names, includeDependents: false);
        var projections = selected.Select(table => new EconomyTableProjection(table, table.Capture())).ToArray();
        var snapshot = ProjectionCheckpoint(projections, selected.Select(table => table.Name));
        if (snapshot.Count == 0)
        {
            return;
        }
        _projecting = true;
        try
        {
            using WorldDbContext world = new(_database.Path) { IsResidentProjection = true };
            world.Database.OpenConnection();
            using var transaction = world.Database.BeginTransaction();
            snapshot.Apply(world);
            transaction.Commit();
            foreach (var table in projections)
            {
                if (table.Rows.Count != 0)
                {
                    table.Table.Projected(world, table.Rows);
                }
            }
            foreach (var sequence in snapshot.Sequences)
            {
                _dirtySequences.Remove(sequence.Name);
            }
        }
        finally
        {
            _projecting = false;
        }
    }

    internal void Observe(IReadOnlyCollection<CombatRowChange> changes)
    {
        InvalidateFits(changes);
        if (!_loaded || _projecting)
        {
            return;
        }
        if (changes.Any(c => c.Table is "WorldMarketDefinition" or "WorldMarketMembership" or "WorldEconomy" or "schema"))
        {
            _prepared.Clear();
        }
        if (changes.Any(c => c.Table == "schema"))
        {
            if (Capture().Count != 0)
            {
                throw new InvalidOperationException("Project economic state before changing the world schema.");
            }
            _loaded = false;
            return;
        }
        var affected = changes.GroupBy(c => c.Table).ToDictionary(g => g.Key, g => g.Select(c => c.Id).Distinct().ToArray());
        // SQLite reports the new rowid when a position's ship key changes. The prior
        // ship is absent from the update hook, so reload membership on that boundary.
        bool positionsChanged = affected.ContainsKey("WorldPositionKey");
        var tables = _tables.Values.Where(t => affected.ContainsKey(t.Name)).ToArray();
        if (tables.Length == 0)
        {
            return;
        }
        using WorldDbContext world = new(_database.Path) { IsResidentProjection = true };
        world.Database.OpenConnection();
        foreach (var table in tables)
        {
            if (positionsChanged && table.Name == "WorldPosition")
            {
                table.Load(world);
            }
            else
            {
                table.Observe(world, affected[table.Name]);
            }
        }
        ObserveTetherAvailability(changes, resident: false);
        ReindexTimedModules(changes);
        ReindexCombatBoosters(changes);
        // External insertions share the same high-water domain, including deletions
        // of the last row and item-to-ship/implant conversions.
        using var command = world.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT name,seq FROM sqlite_sequence";
        SessionPerformance.DatabaseCommand(command.CommandText);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            string name = reader.GetString(0);
            _sequences[name] = Math.Max(_sequences.GetValueOrDefault(name), reader.GetInt64(1));
        }
    }
}
