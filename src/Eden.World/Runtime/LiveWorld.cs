using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Capsuleers;
using Eden.World.Corporations;
using Eden.World.Runtime.Combat;
using Eden.World.Storage;
using Microsoft.Data.Sqlite;

namespace Eden.World.Runtime;

internal sealed record WorldCheckpoint(
    long Generation,
    DateTimeOffset CompletedAt,
    TimeSpan Wait,
    TimeSpan Capture,
    TimeSpan Write,
    long Bytes,
    int? Commands = null,
    int? Connections = null,
    TimeSpan Projection = default,
    TimeSpan Copy = default,
    long CaptureAllocatedBytes = 0,
    long CopyAllocatedBytes = 0,
    long ProjectionAllocatedBytes = 0,
    long WriteAllocatedBytes = 0,
    long CopyBytes = 0,
    TimeSpan MaximumCopyPause = default,
    int CopySteps = 1,
    IReadOnlyList<WorldTableProjection>? ProjectionTables = null,
    TimeSpan MaximumSqliteStep = default,
    TimeSpan MaximumResidentCapture = default,
    TimeSpan ResidentWait = default
);

// The resident relational image preserves the existing transaction, constraint and trigger rules.
// Checkpoints copy bounded SQL page batches, releasing persistence between batches.
// The successful final batch captures immutable state from the same generation.
// Projection and file writing use the detached image.
internal sealed partial class LiveWorld : IDisposable
{
    private static readonly ConcurrentDictionary<string, LiveWorld> s_worlds = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();
    private readonly OwnershipMonitor _ownershipMonitor;
    internal bool IsEntered => _ownershipMonitor.IsEntered || _heldSystems.Value!.Count != 0;
    internal bool HasPersistenceOwnership => _ownershipMonitor.IsEntered;
    internal int WaitingOwners => _ownershipMonitor.WaitingCount;

    internal IDisposable ObserveOwnership(Action<OwnershipTiming> observer) => _ownershipMonitor.Subscribe(observer);

    private readonly object _scheduleGate = new();
    private readonly object _captureGate = new();
    private readonly Queue<WorldCheckpoint> _checkpoints = new();
    private const int RetainedCheckpointReports = 32;
    private readonly string _path;
    private readonly WorldDatabase _database;
    private readonly SqliteConnection _compatibility;
    private readonly string? _compatibilityFile;
    private readonly bool _walCheckpointSource;
    private readonly FileStream _ownership;
    private readonly TimeProvider _clock;
    private readonly Action<SqliteConnection, string>? _persist;
    private readonly Action<SqliteConnection, SqliteConnection>? _copy;
    internal Action<int>? CheckpointStepCompleted { get; set; }
    private readonly Action<string> _report;
    private readonly Action<string> _reportFailure;
    private readonly Action<string> _reportWarning;
    private readonly Action<string> _reportTrace;
    private readonly TimeSpan _checkpointInterval;
    private readonly ITimer _timer;
    private Task<Exception?> _pending = Task.FromResult<Exception?>(null);
    private long _observedDataVersion;
    private long _generation;
    private long _savedGeneration;
    private bool _stopping;
    private bool _disposed;
    private WorldCheckpoint? _lastCheckpoint;
    private Exception? _lastSaveFailure;
    private long _activityCheckpointTicks;

    internal string ConnectionString { get; }
    internal LiveCombatRuntime? Combat => Current.Combat;
    internal LiveReadModels? Reads => Current.Reads;
    internal LiveShipHeat Heat => Current.Heat;
    internal LiveNaniteRepairs Nanites => Current.Nanites;
    internal LiveTractors Tractors => Current.Tractors;
    internal Eden.World.Capsuleers.CapsuleerActivity CapsuleerActivity { get; }
    internal bool MeasureCheckpoints { get; set; }
    internal bool MeasureBotReplay { get; set; }
    internal ConcurrentDictionary<string, long> NpcPopulationCounts { get; } = new(StringComparer.Ordinal);

    internal void CountNpcPopulation(string reason, int count = 1)
    {
        if (MeasureBotReplay && count != 0)
        {
            NpcPopulationCounts.AddOrUpdate(reason, count, (_, previous) => previous + count);
        }
    }

    internal LiveMarketSummaries MarketSummaries { get; } = new();
    internal LiveOwnerDirectory OwnerDirectory { get; }
    internal Eden.World.Structures.StarbaseShipCredentials StarbaseCredentials { get; } = new();
    internal bool StarbasesEnabled { get; }
    internal bool NpcMiningFleetsEnabled { get; }
    private long _inboxRevision;
    internal long InboxRevision => Interlocked.Read(ref _inboxRevision);

    internal void PublishInbox() => Interlocked.Increment(ref _inboxRevision);

    private long _securityPenaltyRevision;
    internal long SecurityPenaltyRevision => Interlocked.Read(ref _securityPenaltyRevision);

    internal void PublishSecurityPenalty() => Interlocked.Increment(ref _securityPenaltyRevision);

    internal LiveTrafficGeometry TrafficGeometry { get; } = new();
    internal long PreparationRevision { get; private set; }
    internal long TrafficTemplateRevision { get; private set; }
    internal TrafficActionDiagnostics TrafficActions { get; } = new();
    internal Dictionary<int, Eden.World.Market.InstitutionalPreparation> InstitutionalSupply { get; } = [];
    internal long CheckpointCopies => Interlocked.Read(ref _checkpointCopies);
    internal bool CheckpointCopying => Volatile.Read(ref _checkpointCopying);
    private long _checkpointCopies;
    private readonly ThreadLocal<List<SqliteConnection>> _sqlConnections = new(() => []);
    internal int SqlConnections => _sqlConnections.Value!.Count;
    internal bool HasOpenSqlTransaction =>
        _sqlConnections.Value!.Any(connection => connection.Handle is { } handle && SQLitePCL.raw.sqlite3_get_autocommit(handle) == 0);

    // External changes enter the resident generation when the explicit connection closes.
    internal bool HasUnpublishedSqlChanges => _sqlConnections.Value!.Any(WorldConnections.HasUnpublishedChanges);

    internal void SqlOpened(SqliteConnection connection) => _sqlConnections.Value!.Add(connection);

    internal void SqlClosed(
        SqliteConnection connection,
        IReadOnlyCollection<CombatRowChange> changes,
        TransactionParticipants? participants = null,
        int? projectionSystem = null,
        IReadOnlySet<int>? committedSystems = null
    )
    {
        _sqlConnections.Value!.Remove(connection);
        if (Economy.IsProjecting)
        {
            return;
        }
        ObserveCommitted(changes, participants, projectionSystem, committedSystems);
    }

    internal void PublishEconomic(
        IReadOnlyCollection<CombatRowChange> changes,
        TransactionParticipants? participants,
        IReadOnlyList<MarketLocation> marketLocations
    ) => ObserveCommitted(changes, participants, residentMarketLocations: marketLocations);

    private void ObserveCommitted(
        IReadOnlyCollection<CombatRowChange> changes,
        TransactionParticipants? participants = null,
        int? projectionSystem = null,
        IReadOnlySet<int>? committedSystems = null,
        IReadOnlyList<MarketLocation>? residentMarketLocations = null
    )
    {
        bool resident = residentMarketLocations is not null;
        if (!resident)
        {
            var securityFits = changes.Where(change => change.Table == "WorldPilotSecurity" && !change.Projection);
            if (securityFits.Any())
            {
                changes = [.. changes, .. securityFits.Select(change => change with { Table = "WorldFitRevision" })];
            }
            Economy.Observe(changes);
        }
        if (changes.Any(change => change.Projection))
        {
            // Projection commits the already-published resident generation. Only
            // later SQL mutations should evict its warmed simulation and views.
            changes = changes.Where(change => !change.Projection).ToArray();
        }
        if (changes.Count == 0)
        {
            return;
        }
        ObserveWalletBalances(changes);
        ObserveLoyaltyBalances(changes);
        if (
            changes.Any(change =>
                change.Table
                    is "WorldPilot"
                        or "WorldCorporation"
                        or "WorldAllianceMember"
                        or "WorldMilitiaEnlistment"
                        or "WorldMilitiaOrganization"
                        or "schema"
            )
        )
        {
            using WorldDbContext directory = new(_compatibility);
            OwnerDirectory.Observe(directory, Economy, changes);
        }
        var marketLocations = residentMarketLocations ?? MarketLocations(changes);
        MarketSummaries.Observe(changes, marketLocations);
        if (
            changes.Any(c => c.Table is "schema" or "WorldMarketMembership" or "WorldEconomy" or "WorldConfigurationState")
            || marketLocations is null && changes.Any(c => c.Table == "WorldMarketDefinition")
        )
        {
            InstitutionalSupply.Clear();
        }
        else if (marketLocations is not null && changes.Any(c => c.Table == "WorldMarketDefinition"))
        {
            foreach (var location in marketLocations)
            {
                if (location.Station <= int.MaxValue)
                {
                    InstitutionalSupply.Remove((int)location.Station);
                }
            }
        }
        if (
            changes.Any(change =>
                change.Table is "WorldSovereigntyHub" or "WorldSovereigntyConflict" or "WorldSovereigntyActivityEvent" or "schema"
            )
        )
        {
            Interlocked.Increment(ref _sovereigntyWorkRevision);
        }
        if (changes.Any(change => change.Table is "WorldWormholeConnection" or "schema"))
        {
            Interlocked.Increment(ref _wormholeRevision);
        }
        if (changes.Any(change => change.Table is "WorldSovereigntyUpgrade" or "schema"))
        {
            Interlocked.Increment(ref _sovereigntyUpgradeRevision);
        }
        if (changes.Any(change => change.Table is "WorldEntosisCycle" or "schema"))
        {
            Interlocked.Increment(ref _entosisCycleRevision);
        }
        TrafficGeometry.Observe(changes);
        CapsuleerRoutines.Observe(changes);
        if (changes.Any(c => c.Table is "WorldItem" or "WorldCapsuleerAgent" or "schema"))
        {
            TrafficTemplateRevision++;
        }
        if (
            changes.Any(c =>
                c.Table
                    is "schema"
                        or "WorldPilot"
                        or "WorldShip"
                        or "WorldFitRevision"
                        or "WorldPositionMembership"
                        or "WorldEconomy"
                        or "WorldConfigurationState"
            )
        )
        {
            PreparationRevision++;
        }
        IReadOnlyCollection<int>? affectedSystems =
            resident && participants is not null ? ParticipantSystems(participants) : committedSystems;
        if (affectedSystems is null && projectionSystem is int source)
        {
            affectedSystems = [source];
        }
        else if (
            affectedSystems is null
            && participants is not null
            && participants.Systems.Count + participants.Pilots.Count + participants.Ships.Count + participants.Resources.Count != 0
        )
        {
            affectedSystems = ParticipantSystems(participants);
        }
        if (affectedSystems is not null && changes.Any(HasExplicitSystem))
        {
            affectedSystems = affectedSystems.Union(changes.Where(HasExplicitSystem).Select(change => change.System!.Value)).ToArray();
        }
        ReconcileHeatMembership(changes);
        if (changes.Any(change => change.Table is "WorldTackle" or "WorldNpcEwar" or "schema"))
        {
            HostilityRevision++;
        }
        if (changes.Any(change => change.Table is "WorldPilot" or "WorldTrafficIdentity" or "schema"))
        {
            PopulationIdentityRevision++;
        }
        foreach (var change in changes)
        {
            if (change.Table is "schema" or "WorldConfigurationState")
            {
                CapsuleerInputReset++;
            }
            if (change.Table == "WorldPilot" && CapsuleerJobs.ContainsKey(change.Id))
            {
                CapsuleerHullRevisions[change.Id] = CapsuleerHullRevisions.GetValueOrDefault(change.Id) + 1;
            }
        }
        if (
            changes.Any(c =>
                c.Table
                    is "WorldCapsuleerAgent"
                        or "WorldCapsuleerSystem"
                        or "WorldCapsuleerPopulation"
                        or "WorldCapsuleerProvisioning"
                        or "WorldCapsuleerSuspension"
                        or "schema"
            )
        )
        {
            CapsuleerRevision++;
            foreach (var change in changes.Where(c => c.Table is "WorldCapsuleerSystem" or "WorldCapsuleerPopulation"))
            {
                CapsuleerSystemRevisions[checked((int)change.Id)] = CapsuleerRevision;
            }
            foreach (var change in changes.Where(c => c.Table is "WorldCapsuleerAgent" or "WorldCapsuleerSuspension"))
            {
                CapsuleerAgentRevisions[change.Id] = CapsuleerRevision;
            }
            if (changes.Any(c => c.Table is "WorldCapsuleerProvisioning" or "schema"))
            {
                CapsuleerMetadataReset = CapsuleerRevision;
            }
        }
        foreach (var change in changes)
        {
            if (change.Table == "schema")
            {
                _pilotSystems.Clear();
                _shipSystems.Clear();
                _shipOwners.Clear();
            }
            else if (change.Table == "WorldPilot")
            {
                _pilotSystems.TryRemove(change.Id, out _);
            }
            else if (change.Table is "WorldPositionMembership" or "WorldShip")
            {
                _shipSystems.TryRemove(change.Id, out _);
                if (_shipOwners.TryGetValue(change.Id, out long pilot))
                {
                    _pilotSystems.TryRemove(pilot, out _);
                    if (change.Table == "WorldShip" && Economy.IsLoaded && !Economy.IsShip(change.Id))
                    {
                        _shipOwners.TryRemove(change.Id, out _);
                    }
                }
            }
        }
        using (MeasureTrafficCommit("traffic.publishMembership"))
        {
            if (resident)
            {
                foreach (long ship in changes.Where(c => c.Table is "WorldShip" or "WorldPositionMembership").Select(c => c.Id).Distinct())
                {
                    if (Economy.ActivePilot(ship) is long pilot)
                    {
                        Economy.TrackPilot(pilot);
                    }
                }
            }
        }
        using (MeasureTrafficCommit("traffic.notifyShared"))
        using (UseShared())
        {
            ObserveState(_shared, changes);
        }
        CombatRowChange[]? deferred = null;
        var recipients = affectedSystems is null ? _systems.Snapshot() : _systems.Existing(affectedSystems);
        if (affectedSystems is null || changes.Any(change => change.Table is "schema" or "WorldConfigurationState" or "WorldAccount"))
        {
            Interlocked.Increment(ref _shared.PresentationRevision);
        }
        using (MeasureTrafficCommit("traffic.notifySystems"))
        {
            foreach (var entry in recipients)
            {
                Interlocked.Increment(ref entry.State.PresentationRevision);
                if (entry.Ownership.IsEntered)
                {
                    using var context = UseSystem(entry.Id);
                    ApplyPendingChanges(entry.State);
                    ObserveState(entry.State, changes);
                    continue;
                }
                // A scoped commit can discover additional recipients after it acquires
                // its participants. Deliver to an idle owner without waiting on it.
                using var ownership = resident && affectedSystems is not null ? entry.TryEnter("committed system changes") : null;
                if (ownership is null)
                {
                    entry.State.DeferChanges(deferred ??= changes.ToArray());
                    continue;
                }
                using var recipient = UseSystem(entry.Id);
                ApplyPendingChanges(entry.State);
                ObserveState(entry.State, changes);
            }
        }
        if (changes.Count != 0)
        {
            CapsuleerActivity.Wake();
        }
    }

    private static bool HasExplicitSystem(CombatRowChange change) =>
        change.System.HasValue
        && (
            change.Table is "WorldNpc" or "WorldMiningSite" or "WorldMission" or "WorldVacantShip" or "WorldDeployedCargoContainer"
            || change.Table == "WorldAsteroidGeometry" && IncursionObjectIds.IsOre(change.Id)
        );

    private static void ObserveState(LiveSystemState state, IReadOnlyCollection<CombatRowChange> changes)
    {
        state.Heat.Observe(changes);
        state.Nanites.Observe(changes);
        state.Tractors.Observe(changes);
        state.Reads?.Observe(changes);
        state.Combat?.Observe(changes);
    }

    private long _sovereigntyWorkRevision;
    private long _entosisCycleRevision;
    private long _wormholeRevision;
    private long _sovereigntyUpgradeRevision;

    internal long WormholeRevision => Volatile.Read(ref _wormholeRevision);
    internal long SovereigntyUpgradeRevision => Volatile.Read(ref _sovereigntyUpgradeRevision);
    internal long SovereigntyWorkRevision => Volatile.Read(ref _sovereigntyWorkRevision);
    internal long EntosisCycleRevision => Volatile.Read(ref _entosisCycleRevision);

    internal long CapsuleerRevision { get; private set; }
    internal long CapsuleerMetadataReset { get; private set; }
    internal Dictionary<int, long> CapsuleerSystemRevisions { get; } = [];
    internal Dictionary<long, long> CapsuleerAgentRevisions { get; } = [];
    internal long PopulationIdentityRevision { get; private set; }
    internal long HostilityRevision { get; private set; }
    internal Dictionary<long, long> CapsuleerHullRevisions { get; } = [];
    internal long CapsuleerInputReset { get; private set; }
    internal Eden.World.Runtime.Economy.ResidentEconomy Economy { get; }
    internal ProjectNoticeQueue<CorporationGoalChange> CorporationGoalNotices { get; } = new();
    internal ProjectNoticeQueue<FreelanceProjectChange> FreelanceProjectNotices { get; } = new();
    internal LiveCapsuleerRoutines CapsuleerRoutines { get; }
    internal Dictionary<long, CapsuleerJob> CapsuleerJobs { get; } = [];

    // These versions describe the resident SQL image, which is the source for every backup.
    // Successful file saves cannot clear differences that have not reached that image.
    internal Dictionary<long, CapsuleerJob> ProjectedCapsuleerJobs { get; } = [];
    internal Dictionary<long, MinerCheckpoint> ProjectedMiners { get; } = [];
    internal Dictionary<long, HaulerCheckpoint> ProjectedHaulers { get; } = [];
    internal Dictionary<long, MinerCheckpoint> MinerCheckpoints { get; } = [];
    internal Dictionary<long, HaulerCheckpoint> HaulerCheckpoints { get; } = [];
    internal HashSet<long> MilitiaPatrolPilots { get; } = [];
    internal Dictionary<long, CapsuleerCareer> CapsuleerWorkerChanges { get; } = [];
    internal MinerCheckpoint? MinerCheckpoint => MinerCheckpoints.Values.FirstOrDefault();
    internal HaulerCheckpoint? HaulerCheckpoint => HaulerCheckpoints.Values.FirstOrDefault();

    internal void ObjectsChanged()
    {
        Interlocked.Increment(ref _generation);
        Interlocked.Increment(ref Current.PresentationRevision);
    }

    // Economic commits publish their known participant versions in ObserveCommitted.
    // Their shared coordinator context must not invalidate unrelated presentations.
    internal void EconomicObjectsChanged() => Interlocked.Increment(ref _generation);

    internal LivePresentationVersion PresentationVersion(int system) =>
        new(Volatile.Read(ref _shared.PresentationRevision), Volatile.Read(ref _systems.Get(system).State.PresentationRevision));

    internal static void CatalogChanged(string path)
    {
        foreach (
            var world in s_worlds.Values.Where(w =>
                string.Equals(
                    Path.Combine(Path.GetDirectoryName(w._path)!, "catalog.sqlite"),
                    Path.GetFullPath(path),
                    StringComparison.OrdinalIgnoreCase
                )
            )
        )
        {
            using var ownership = world.EnterCoordinated("catalog change");
            world.Combat?.Clear();
            world.Reads?.Clear();
            world.Heat.InvalidateProfiles();
            Interlocked.Increment(ref world._shared.PresentationRevision);
        }
    }

    internal WorldCheckpoint? LastCheckpoint => Volatile.Read(ref _lastCheckpoint);
    internal Exception? LastSaveFailure => Volatile.Read(ref _lastSaveFailure);
    internal IReadOnlyList<WorldCheckpoint> RecentCheckpoints
    {
        get
        {
            using (Acquire())
            {
                return _checkpoints.ToArray();
            }
        }
    }
    internal Task PendingSave
    {
        get
        {
            lock (_scheduleGate)
            {
                return _pending;
            }
        }
    }

    internal Eden.Gameplay.Fleets.ICooperativeFleets? Fleets { get; }
    internal Eden.Gameplay.Agents.IMissionExpiryEvents? MissionExpiryEvents { get; }
    internal Eden.Gameplay.Flight.ICapitalInventoryEvents? InventoryEvents { get; }
    internal IBountyPayoutEvents? BountyPayoutEvents { get; }
    internal IPilotCombatPresence? CombatPresence { get; }
    internal bool PlayerBounties { get; }
    internal Eden.World.Combat.EssBankStore? Ess { get; }
    private readonly Eden.World.Redemption.AccountLoginMilestoneStore? _loginMilestones;
    internal ConcurrentDictionary<int, (long From, long Until)> SleeperEscalationViews { get; } = [];
    internal Eden.Gameplay.Characters.IJumpCloneLossEvents? JumpCloneLossEvents { get; }
    internal Eden.Gameplay.Characters.IHomeStationMoveEvents? HomeStationMoveEvents { get; }
    internal Eden.Gameplay.Targeting.IPilotTargetLocks? TargetLocks { get; }
    internal ConcurrentDictionary<long, Eden.World.Structures.ResidentStructureControl> StructureControllers { get; } = [];
    internal ConcurrentDictionary<long, Eden.World.Structures.StructureFittingCacheEntry> StructureFittings { get; } = [];

    internal LiveWorld(
        WorldDatabase database,
        TimeProvider clock,
        Action<string>? report = null,
        Action<SqliteConnection, string>? persist = null,
        bool combatObjects = true,
        bool residentReads = true,
        bool simulationObjects = true,
        Action<SqliteConnection, SqliteConnection>? copy = null,
        Eden.Gameplay.Fleets.ICooperativeFleets? fleets = null,
        Eden.Gameplay.Targeting.IPilotTargetLocks? targetLocks = null,
        bool diskCheckpointCapture = false,
        Eden.Gameplay.Agents.IMissionExpiryEvents? missionExpiryEvents = null,
        Eden.Gameplay.Flight.ICapitalInventoryEvents? inventoryEvents = null,
        IBountyPayoutEvents? bountyPayoutEvents = null,
        Eden.Gameplay.Characters.IJumpCloneLossEvents? jumpCloneLossEvents = null,
        Eden.Gameplay.Characters.IHomeStationMoveEvents? homeStationMoveEvents = null,
        IPilotCombatPresence? combatPresence = null,
        bool playerBounties = false,
        Eden.World.Combat.EssBankStore? ess = null,
        Eden.World.Redemption.AccountLoginMilestoneStore? loginMilestones = null,
        bool starbases = false,
        bool npcMiningFleets = false,
        bool diskSqliteBacking = false
    )
    {
        Fleets = fleets;
        MissionExpiryEvents = missionExpiryEvents;
        InventoryEvents = inventoryEvents;
        BountyPayoutEvents = bountyPayoutEvents;
        CombatPresence = combatPresence;
        PlayerBounties = playerBounties;
        StarbasesEnabled = starbases;
        NpcMiningFleetsEnabled = npcMiningFleets;
        Ess = ess;
        _loginMilestones = loginMilestones;
        JumpCloneLossEvents = jumpCloneLossEvents;
        HomeStationMoveEvents = homeStationMoveEvents;
        TargetLocks = targetLocks;
        _database = database;
        _ownershipMonitor = new("world", _gate);
        _path = Path.GetFullPath(database.Path);
        _shared = new(this, database, clock, combatObjects, residentReads, simulationObjects);
        _systems = new(
            system => new(this, database, clock, combatObjects, residentReads, simulationObjects, system),
            () => _heldSystems.Value!.Count == 0 || _ownershipMonitor.IsEntered
        );
        CapsuleerActivity = new(database, clock, this);
        CapsuleerRoutines = new(this, _path);
        Economy = new(this, database);
        _clock = clock;
        _report = report ?? ServerLog.Console.Debug;
        _reportFailure = report ?? ServerLog.Console.Error;
        _reportWarning = report ?? ServerLog.Console.Warning;
        _reportTrace = report ?? ServerLog.Console.Trace;
        _persist = persist;
        _copy = copy;
        _diskCheckpointCapture = diskCheckpointCapture;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        _ownership = new(_path + ".owner", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            WorldScratchFiles.Reclaim(_path);
            _compatibilityFile = diskSqliteBacking ? WorldScratchFiles.CreateLiveSqlite(_path) : null;
            ConnectionString = new SqliteConnectionStringBuilder
            {
                DataSource = _compatibilityFile ?? "eden-world-" + Guid.NewGuid().ToString("N"),
                Mode = diskSqliteBacking ? SqliteOpenMode.ReadWrite : SqliteOpenMode.Memory,
                Cache = SqliteCacheMode.Shared,
                ForeignKeys = true,
                Pooling = false,
            }.ToString();
            _compatibility = new(ConnectionString);
            _compatibility.Open();
            ConfigureCompatibilityConnection(_compatibility);
            using (var disk = WorldConnections.FileConnection(_path))
            {
                disk.Open();
                // Finish any previous WAL before installing standalone checkpoint files.
                UseStandaloneJournal(disk);
                using var copyPhase = SessionPerformance.Phase("startup.worldCopy");
                disk.BackupDatabase(_compatibility);
            }
            if (_compatibilityFile is not null && _copy is null)
            {
                // Only the disposable live image uses WAL. Writers and automatic WAL
                // checkpoints remain serialized by the persistence owner.
                using var journal = _compatibility.CreateCommand();
                journal.CommandText = "PRAGMA main.journal_mode=WAL";
                _walCheckpointSource = string.Equals(journal.ExecuteScalar() as string, "wal", StringComparison.OrdinalIgnoreCase);
            }
            _observedDataVersion = DataVersion();
            using (WorldDbContext directory = new(_compatibility))
            {
                using var directoryPhase = SessionPerformance.Phase("startup.ownerDirectory");
                OwnerDirectory = new(directory);
                Eden.World.Maps.MapStatisticsCheckpoint.Restore(directory, MapStatistics, SimulationTime);
                (Fleets as Eden.World.Fleets.CooperativeFleetStore)?.Restore(directory);
            }
            if (!s_worlds.TryAdd(_path, this))
            {
                throw new InvalidOperationException("This world already has a resident owner.");
            }
            using (SessionPerformance.Phase("startup.heat"))
            {
                Heat.Warm();
            }
            using (Enter())
            {
                Nanites.Advance(clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());
            }
            _checkpointInterval = TimeSpan.FromSeconds(database.Settings.Simulation.CheckpointSeconds);
            _timer = clock.CreateTimer(_ => QueueSave(), null, _checkpointInterval, _checkpointInterval);
            _mapStatisticsTimer = clock.CreateTimer(_ => SampleMapPilotsOnTimer(), null, MapSampleInterval, MapSampleInterval);
        }
        catch
        {
            if (Find(_path) == this)
            {
                s_worlds.TryRemove(_path, out _);
            }
            CloseCompatibility();
            throw;
        }
    }

    internal static LiveWorld? Find(string path) =>
        string.IsNullOrEmpty(path) ? null
        : s_worlds.TryGetValue(path, out var world) ? world
        : s_worlds.GetValueOrDefault(Path.GetFullPath(path));

    internal IDisposable Enter([CallerMemberName] string operation = "", int? systemId = null)
    {
        if (systemId is int specified && CurrentSystem != specified)
        {
            var coordinated = new CoordinatedLease { First = UseSystem(specified) };
            try
            {
                coordinated.Second = EnterSimulation(operation, specified);
                return coordinated;
            }
            catch
            {
                coordinated.Dispose();
                throw;
            }
        }
        if (CurrentSystem is int system)
        {
            return EnterSimulation(operation, system);
        }
        bool nested = _ownershipMonitor.IsEntered;
        var lease = EnterPersistence(operation);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_stopping && !nested)
            {
                throw new InvalidOperationException("The resident world is shutting down.");
            }
            AdvanceEffects(_shared);
            if (!nested)
            {
                AdvanceSystemHeat();
            }
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private const int SlowOwnershipMilliseconds = 250;
    private string? _ownerDescription;
    private CapsuleerJob? _trafficJob;
    private int _trafficSystem;

    internal SessionPerformance? MeasureTrafficCommit(string phase) =>
        MeasureBotReplay && _trafficJob?.Action is CapsuleerAction.Trade or CapsuleerAction.Prepare
            ? SessionPerformance.Phase(phase)
            : null;

    internal void ObserveTrafficJob(CapsuleerJob job, int system)
    {
        _ownershipMonitor.AttributeSystem(system);
        _trafficJob = job;
        _trafficSystem = system;
    }

    private IDisposable Acquire([CallerMemberName] string operation = "", int? systemId = null)
    {
        if (Monitor.IsEntered(_gate))
        {
            return _ownershipMonitor.Enter(operation, systemId);
        }
        var lease = new Lease(this);
        lease.Ownership = _ownershipMonitor.Enter(operation, systemId);
        Volatile.Write(ref _ownerDescription, SessionLatency.CurrentDescription ?? operation);
        lease.Started = Stopwatch.GetTimestamp();
        return lease;
    }

    private sealed class Lease(LiveWorld world) : IDisposable
    {
        internal IDisposable? Ownership;
        internal long Started;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref Ownership, null) is { } ownership)
            {
                string? operation = world._ownerDescription;
                CapsuleerJob? job = world._trafficJob;
                int system = world._trafficSystem;
                world._trafficJob = null;
                Volatile.Write(ref world._ownerDescription, null);
                var elapsed = Stopwatch.GetElapsedTime(Started);
                ownership.Dispose();
                if (elapsed.TotalMilliseconds >= SlowOwnershipMilliseconds)
                {
                    string detail = job is null ? "" : $" Included {job.Action} for pilot {job.PilotId} in system {system}.";
                    ServerLog.Console.Warning($"Slow world owner {operation}: {elapsed.TotalMilliseconds:F2} ms held.{detail}");
                }
            }
        }
    }

    internal void ConfigureCompatibilityConnection(SqliteConnection connection)
    {
        if (_compatibilityFile is null)
        {
            return;
        }
        // Limit SQLite's usual page cache size and let the OS reclaim file pages. The scratch image can be
        // rebuilt from the durable checkpoint after a crash. Keep SQLite transaction journaling enabled.
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA main.cache_size=-32768; PRAGMA main.mmap_size=0; PRAGMA main.synchronous=OFF";
        command.ExecuteNonQuery();
    }

    private void CloseCompatibility()
    {
        try
        {
            WorldScratchFiles.Close(_compatibility, _compatibilityFile);
        }
        finally
        {
            _ownership.Dispose();
        }
    }

    private long DataVersion()
    {
        using var command = _compatibility.CreateCommand();
        command.CommandText = "PRAGMA data_version";
        SessionPerformance.CheckpointMetadataCommand(command.CommandText);
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private long ObserveGeneration()
    {
        long version = DataVersion();
        if (version != _observedDataVersion)
        {
            _observedDataVersion = version;
            Interlocked.Increment(ref _generation);
        }
        return Interlocked.Read(ref _generation);
    }

    private Task<Exception?> QueueSave(bool duringShutdown = false)
    {
        lock (_scheduleGate)
        {
            if (_disposed || _stopping && !duringShutdown || !_pending.IsCompleted)
            {
                return _pending;
            }
            // Timers and save requests must not inherit a session's diagnostic or operation scope.
            using (ExecutionContext.SuppressFlow())
            {
                _pending = Task.Run(Save);
            }
            return _pending;
        }
    }

    internal async Task FlushAsync()
    {
        if (IsEntered)
        {
            throw new InvalidOperationException("Complete world connections before awaiting a durable checkpoint.");
        }
        long target;
        using (Acquire())
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            target = ObserveGeneration();
        }
        while (true)
        {
            // Synchronous durable-close callers may hold a UI circuit's synchronization context.
            if (await QueueSave(duringShutdown: true).ConfigureAwait(false) is { } failure)
            {
                ExceptionDispatchInfo.Capture(failure).Throw();
            }
            using (Acquire())
            {
                if (_savedGeneration >= target)
                {
                    return;
                }
            }
        }
    }

    internal WorldSnapshot? CaptureSnapshot()
    {
        if (IsEntered)
        {
            throw new InvalidOperationException("Release world ownership before capturing a checkpoint.");
        }
        lock (_captureGate)
        {
            return _copy is null ? CaptureIncrementalSnapshot() : CaptureAtomicSnapshot();
        }
    }

    private static long CheckpointSize(SqliteConnection database)
    {
        using var size = database.CreateCommand();
        size.CommandText = "SELECT page_count*page_size FROM pragma_page_count(),pragma_page_size()";
        SessionPerformance.CheckpointMetadataCommand(size.CommandText);
        return Convert.ToInt64(size.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private WorldSnapshot? CaptureAtomicSnapshot()
    {
        using var context = UseShared();
        long started = Stopwatch.GetTimestamp();
        SqliteConnection? database = null;
        bool transferred = false;
        try
        {
            WorldResidentCapture captured;
            TimeSpan wait;
            TimeSpan copy;
            long copyAllocated;
            using (EnterPersistence("checkpoint capture"))
            {
                wait = Stopwatch.GetElapsedTime(started);
                if (_disposed)
                {
                    return null;
                }
                if (SqlConnections != 0)
                {
                    throw new InvalidOperationException("Complete world connections before capturing a checkpoint.");
                }
                if (CaptureResidents() is not { } resident)
                {
                    return null;
                }
                captured = resident;
                // System owners and registry admission are released. Persistence remains
                // held so SQL cannot advance beyond the captured resident generation.
                database = new("Data Source=:memory:;Pooling=False;Foreign Keys=True");
                long allocated = GC.GetAllocatedBytesForCurrentThread();
                long copyStarted = Stopwatch.GetTimestamp();
                database.Open();
                Volatile.Write(ref _checkpointCopying, true);
                Interlocked.Increment(ref _checkpointCopies);
                try
                {
                    _copy!(_compatibility, database);
                }
                finally
                {
                    Volatile.Write(ref _checkpointCopying, false);
                }
                copy = Stopwatch.GetElapsedTime(copyStarted);
                copyAllocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            }
            var snapshot = new WorldSnapshot(
                database,
                captured.Combat,
                captured.Generation,
                wait + captured.Wait,
                captured.Capture,
                captured.Heat,
                captured.Tractors,
                captured.Miners,
                captured.Haulers,
                captured.Activity,
                captured.Jobs,
                copy,
                captured.AllocatedBytes,
                copyAllocated,
                CheckpointSize(database),
                captured.Routines,
                captured.Economy,
                mapStatistics: captured.MapStatistics,
                fleets: captured.Fleets,
                maximumResidentCapture: captured.Wait + captured.Capture,
                residentWait: captured.Wait
            );
            transferred = true;
            return snapshot;
        }
        finally
        {
            if (!transferred)
            {
                database?.Dispose();
            }
        }
    }

    private Exception? Save()
    {
        using var metrics = SessionPerformance.Begin("checkpoint", message => Report(message, trace: true), force: MeasureCheckpoints);
        try
        {
            using var snapshot = CaptureSnapshot();
            if (snapshot is null)
            {
                return null;
            }
            var projection = snapshot.Project(MeasureCheckpoints);
            long started = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            if (_persist is null && snapshot.CaptureFile is { } captureFile)
            {
                snapshot.Database.Close();
                InstallCheckpointFile(captureFile, _path);
            }
            else
            {
                (_persist ?? PersistSnapshot)(snapshot.Database, _path);
            }
            TimeSpan write = Stopwatch.GetElapsedTime(started);
            long writeAllocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            WorldCheckpoint completed = new(
                snapshot.Generation,
                _clock.GetUtcNow(),
                snapshot.Wait,
                snapshot.Capture,
                write,
                new FileInfo(_path).Length,
                metrics?.Commands,
                metrics?.Connections,
                projection,
                snapshot.Copy,
                snapshot.CaptureAllocatedBytes,
                snapshot.CopyAllocatedBytes,
                snapshot.ProjectionAllocatedBytes,
                writeAllocated,
                snapshot.CopyBytes,
                snapshot.MaximumCopyPause,
                snapshot.CopySteps,
                snapshot.ProjectionTables,
                snapshot.MaximumSqliteStep,
                snapshot.MaximumResidentCapture,
                snapshot.ResidentWait
            );
            using (Acquire())
            {
                _savedGeneration = snapshot.Generation;
                Volatile.Write(ref _lastCheckpoint, completed);
                Volatile.Write(ref _lastSaveFailure, null);
                _checkpoints.Enqueue(completed);
                while (_checkpoints.Count > RetainedCheckpointReports)
                {
                    _checkpoints.Dequeue();
                }
            }
            string timing = string.Create(
                CultureInfo.InvariantCulture,
                $"World checkpoint {completed.Generation}: wait={completed.Wait.TotalMilliseconds:F2} ms, "
                    + $"capture={completed.Capture.TotalMilliseconds:F2} ms, copy={completed.Copy.TotalMilliseconds:F2} ms, "
                    + $"project={projection.TotalMilliseconds:F2} ms, "
                    + $"write={write.TotalMilliseconds:F2} ms, bytes={completed.Bytes}, copyBytes={completed.CopyBytes}, "
                    + $"maxCopyPause={completed.MaximumCopyPause.TotalMilliseconds:F2} ms, copySteps={completed.CopySteps}, "
                    + $"maxSqliteStep={completed.MaximumSqliteStep.TotalMilliseconds:F2} ms, "
                    + $"maxResidentCapture={completed.MaximumResidentCapture.TotalMilliseconds:F2} ms, "
                    + $"residentWait={completed.ResidentWait.TotalMilliseconds:F2} ms, "
                    + $"allocated capture/copy/project/write={completed.CaptureAllocatedBytes}/{completed.CopyAllocatedBytes}/"
                    + $"{completed.ProjectionAllocatedBytes}/{completed.WriteAllocatedBytes}."
            );
            if ((completed.Wait + completed.Capture + completed.Copy).TotalMilliseconds >= SlowOwnershipMilliseconds)
            {
                Report(timing, _reportWarning);
            }
            else
            {
                Report(timing);
            }
            if (snapshot.NpcMarketOrders is { } orders)
            {
                try
                {
                    Economy.RebaseSavedNpcMarketOrders(_compatibility, orders);
                }
                catch (Exception exception)
                {
                    Report($"World checkpoint market rebase deferred: {exception.Message}", failure: true);
                }
            }
            try
            {
                Economy.RebaseSavedHistories(_compatibility, snapshot.Economy);
            }
            catch (Exception exception)
            {
                Report($"World checkpoint history rebase deferred: {exception.Message}", failure: true);
            }
            return null;
        }
        catch (Exception exception)
        {
            Volatile.Write(ref _lastSaveFailure, exception);
            Report($"World checkpoint failed; resident changes remain pending: {WorldSnapshot.DescribeFailure(exception)}", failure: true);
            return exception;
        }
    }

    internal static void PersistSnapshot(SqliteConnection snapshot, string path)
    {
        string staging = WorldScratchFiles.StagingPath(path);
        try
        {
            using (var disk = WorldConnections.FileConnection(staging))
            {
                disk.Open();
                snapshot.BackupDatabase(disk);
                UseStandaloneJournal(disk);
            }
            InstallCheckpointFile(staging, path);
        }
        finally
        {
            WorldScratchFiles.Delete(staging);
        }
    }

    private static void UseStandaloneJournal(SqliteConnection disk)
    {
        using var command = disk.CreateCommand();
        command.CommandText = "PRAGMA main.journal_mode=DELETE";
        SessionPerformance.CheckpointMetadataCommand(command.CommandText);
        if (!string.Equals(command.ExecuteScalar() as string, "delete", StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("The checkpoint database could not switch to a standalone rollback journal.");
        }
    }

    private static void InstallCheckpointFile(string staging, string path)
    {
        using (FileStream file = new(staging, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            file.Flush(flushToDisk: true);
        }
        if (File.Exists(path))
        {
            File.Replace(staging, path, path + ".previous");
        }
        else
        {
            File.Move(staging, path);
        }
    }

    private void Report(string message, bool failure = false, bool trace = false) =>
        Report(
            message,
            failure ? _reportFailure
                : trace ? _reportTrace
                : _report
        );

    private static void Report(string message, Action<string> report)
    {
        try
        {
            report(message);
        }
        catch (Exception)
        {
            // A closed log sink must not turn a completed checkpoint into a failed save.
        }
    }

    public void Dispose()
    {
        if (IsEntered)
        {
            throw new InvalidOperationException("Complete world connections before shutting down the resident world.");
        }
        lock (_scheduleGate)
        {
            if (_disposed)
            {
                return;
            }
            _stopping = true;
            _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            _mapStatisticsTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        }
        try
        {
            FlushAsync().GetAwaiter().GetResult();
        }
        catch
        {
            lock (_scheduleGate)
            {
                _stopping = false;
                _timer.Change(_checkpointInterval, _checkpointInterval);
                _mapStatisticsTimer.Change(MapSampleInterval, MapSampleInterval);
            }
            throw;
        }
        lock (_captureGate)
        {
            using (Acquire())
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;
                s_worlds.TryRemove(_path, out _);
                CloseCompatibility();
            }
        }
        _timer.Dispose();
        _mapStatisticsTimer.Dispose();
    }
}
