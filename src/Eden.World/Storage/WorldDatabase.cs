using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Catalog;
using Eden.World.Configuration;

namespace Eden.World.Storage;

public sealed record WorldDatabase(string Path)
{
    internal bool GuardGameplaySql { get; set; }

    private Eden.World.Market.LiveMarketSnapshotCatalog? _marketSnapshot;
    public Eden.World.Market.LiveMarketSnapshotCatalog MarketSnapshot => _marketSnapshot ??= new(this);
    private Eden.World.Capsuleers.TrafficSnapshot? _traffic;
    internal Eden.World.Capsuleers.TrafficSnapshot Traffic => _traffic ??= ReadTraffic();
    internal string TrafficSnapshotPath =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!, "traffic.sqlite");

    internal void LoadTraffic() => _traffic = ReadTraffic();

    private Eden.World.Capsuleers.TrafficSnapshot ReadTraffic()
    {
        string path = TrafficSnapshotPath;
        if (!File.Exists(path))
        {
            return Eden.World.Capsuleers.TrafficSnapshot.Empty;
        }
        try
        {
            using CatalogDbContext catalog = new(CatalogPath);
            return Eden.World.Capsuleers.TrafficSnapshot.Read(path, Eden.World.Capsuleers.TrafficSnapshot.Fingerprint(catalog), catalog);
        }
        catch (Exception error)
            when (error is IOException or InvalidDataException or System.Text.Json.JsonException or Microsoft.Data.Sqlite.SqliteException)
        {
            Console.Error.WriteLine($"Traffic snapshot unavailable; using generated travelers: {error.Message}");
            return Eden.World.Capsuleers.TrafficSnapshot.Empty;
        }
    }

    internal WorldConfigurationSlot Configuration { get; } = WorldConfigurationSlot.For(Path);
    public Eden.Gameplay.Configuration.WorldSettings Settings => Configuration.Settings;
    public CatalogProvider Catalog => CatalogProvider.Open(CatalogPath);
    internal object MotionLock { get; } = new();
    private OwnershipMonitor? _movementOwnership;

    internal IDisposable EnterMovement([CallerMemberName] string operation = "", int? systemId = null) =>
        Eden.World.Runtime.LiveWorld.Find(Path)?.Enter(operation, systemId)
        ?? LazyInitializer.EnsureInitialized(ref _movementOwnership, () => new("database movement", MotionLock)).Enter(operation, systemId);

    private long _bookmarkRevision;
    private long _accessGroupRevision;
    private long _contractRevision;
    internal long BookmarkRevision => Volatile.Read(ref _bookmarkRevision);
    internal long AccessGroupRevision => Volatile.Read(ref _accessGroupRevision);
    internal long ContractRevision => Volatile.Read(ref _contractRevision);

    internal void NotifyBookmarksChanged() => Interlocked.Increment(ref _bookmarkRevision);

    internal void NotifyContractsChanged() => Interlocked.Increment(ref _contractRevision);

    internal void NotifyAccessGroupsChanged()
    {
        Interlocked.Increment(ref _accessGroupRevision);
        NotifyBookmarksChanged();
        Eden.World.Runtime.LiveWorld.Find(Path)?.Economy.RefreshIndustryFacilities();
    }

    internal ConcurrentDictionary<int, long> CorporationContactStamps { get; } = new();
    internal ConcurrentDictionary<long, long> SavedFittingStamps { get; } = new();
    internal ConcurrentDictionary<int, int> MotionStamps { get; } = new();
    internal ConcurrentDictionary<long, int> CollisionStamps { get; } = new();
    internal ConcurrentDictionary<int, long> PopulationStamps { get; } = new();
    internal ConcurrentDictionary<int, long> PopulationDeadlines { get; } = new();
    public string OriginalCatalogPath =>
        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!, "catalog.sqlite");
    private string? _catalogPath;
    public string CatalogPath => _catalogPath ??= Eden.World.Skills.SkillPackageActivation.CatalogPath(Path, OriginalCatalogPath);
    internal IReadOnlyDictionary<int, Eden.Gameplay.Skills.PublishedSkillDefinition> PublishedSkills => Catalog.PublishedSkills;

    internal void ResetSkillCatalog()
    {
        _catalogPath = null;
    }
}
