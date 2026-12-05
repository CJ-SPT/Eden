using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Configuration;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Capsuleers;

[Injectable(InjectionType.Singleton)]
internal sealed class CapsuleerBackgroundPreparation(
    WorldDatabase database,
    TimeProvider clock,
    IWorldSynchronization synchronization,
    CapsuleerActivitySource activity,
    CapsuleerScheduler scheduler
) : ICapsuleerBackgroundPreparation, IDisposable
{
    private static readonly TimeSpan ExpansionBacklogLimit = TimeSpan.FromMilliseconds(250);
    private readonly Lock _gate = new();
    private readonly CapsuleerProvisioner _provisioner = new(database, clock);
    private readonly Dictionary<int, int> _completed = [];
    private readonly Dictionary<int, CapsuleerRetry> _systemRetries = [];
    private readonly Dictionary<CapsuleerScheduler.InboundPreparation, CapsuleerRetry> _inboundRetries = [];
    private readonly long _started = clock.GetTimestamp();
    private Queue<Queue<int>>? _unvisitedSystems;
    private int _lastSystem;

    private long NowTicks => clock.GetElapsedTime(_started).Ticks;

    public Task Changed => activity.MembershipChanged;

    public CapsuleerBackgroundTurn PrepareNext(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_gate)
        {
            var human = activity.Read();
            var occupied = human.ActiveSystems;
            var policy = database.Settings.Capsuleers;
            if (!human.Active)
            {
                _inboundRetries.Clear();
                if (_unvisitedSystems is null)
                {
                    _systemRetries.Clear();
                }
                return new(ReadProgress(occupied), null, true);
            }
            if (_unvisitedSystems is null && policy.Enabled && policy.PrepareUnvisitedSystems && LiveWorld.Find(database.Path) is not null)
            {
                _unvisitedSystems = UnvisitedStations(policy);
            }
            var inboundRequests = scheduler.InboundPreparations();
            foreach (int system in _systemRetries.Keys.Where(system => _unvisitedSystems is null && !occupied.Contains(system)).ToArray())
            {
                _systemRetries.Remove(system);
            }
            foreach (var request in _inboundRetries.Keys.Where(request => !inboundRequests.Contains(request)).ToArray())
            {
                _inboundRetries.Remove(request);
            }
            long now = NowTicks;
            var progress = ReadProgress(occupied);
            var inbound = inboundRequests.FirstOrDefault(request => Ready(_inboundRetries, request, now));
            if (inbound is not null)
            {
                try
                {
                    long? pilot = _provisioner.PrepareBackgroundInbound(inbound, synchronization, cancellationToken);
                    scheduler.InboundPrepared(inbound, pilot);
                    _inboundRetries.Remove(inbound);
                }
                catch (CapsuleerBlueprintNotPreparedException)
                {
                    Defer(_inboundRetries, inbound);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    // Keep this exact visitor cursor pending. Already committed visitors
                    // are reused by the normal provisioning operation on retry.
                    Defer(_inboundRetries, inbound);
                    return new(progress, inbound.Gate.ObserverSystemId, false) { Failure = error.Message };
                }
                return new(progress, inbound.Gate.ObserverSystemId, false);
            }
            int target = occupied
                .Where(system => !_completed.ContainsKey(system) && Ready(_systemRetries, system, now))
                .OrderBy(system => system <= _lastSystem)
                .ThenBy(system => system)
                .FirstOrDefault();
            bool foreground = target != 0;
            bool atCapacity = false;
            Queue<int>? band = null;
            if (!foreground && _unvisitedSystems is { Count: > 0 })
            {
                int cap = policy.ActivePilotCap;
                if (cap > 0)
                {
                    using var owner = synchronization.Enter("background population capacity");
                    atCapacity = LiveWorld.Find(database.Path)?.Economy.AdmittedCapsuleerCount >= cap;
                }
                if (!atCapacity)
                {
                    if (scheduler.Read().OldestDelayTicks >= ExpansionBacklogLimit.Ticks)
                    {
                        // Let existing jobs catch up before founding more background pilots.
                        return new(progress, null, false) { RetryLater = true, RetryAfter = ExpansionBacklogLimit };
                    }
                    band = NextUnvisitedBand(now);
                    target = band?.Peek() ?? 0;
                }
            }
            if (target == 0)
            {
                long? retry = _systemRetries.Values.Concat(_inboundRetries.Values).Select(value => (long?)value.DueTicks).Min();
                bool complete =
                    progress.CompletedSystems == progress.TotalSystems
                    && inboundRequests.Count == 0
                    && (atCapacity || _unvisitedSystems is null or { Count: 0 });
                return new(progress, null, complete)
                {
                    RetryLater = !complete,
                    RetryAfter = retry is long deadline ? TimeSpan.FromTicks(Math.Max(0, deadline - now)) : null,
                };
            }
            if (foreground)
            {
                _lastSystem = target;
            }
            try
            {
                var turn = _provisioner.PrepareBackgroundSystem(
                    target,
                    synchronization,
                    () => foreground ? activity.Read().ActiveSystems.Contains(target) : activity.Read().Active,
                    cancellationToken
                );
                if (turn is null)
                {
                    if (band is not null)
                    {
                        band.Enqueue(band.Dequeue());
                    }
                    return new(progress, target, false) { RetryLater = true };
                }
                if (turn.CreatedPilotId is long pilot)
                {
                    scheduler.PopulationPrepared(target, pilot);
                }
                if (!turn.HasMoreWork)
                {
                    _completed[target] = turn.PendingCommunities;
                }
                _systemRetries.Remove(target);
                var updated = ReadProgress(occupied);
                return new(
                    updated,
                    target,
                    !turn.HasMoreWork
                        && updated.CompletedSystems == updated.TotalSystems
                        && inboundRequests.Count == 0
                        && _unvisitedSystems is null or { Count: 0 }
                );
            }
            catch (CapsuleerBlueprintNotPreparedException)
            {
                Defer(_systemRetries, target);
                return new(ReadProgress(occupied), target, false);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                Defer(_systemRetries, target);
                return new(ReadProgress(occupied), target, false) { Failure = error.Message };
            }
        }
    }

    private Queue<Queue<int>> UnvisitedStations(CapsuleerPopulationPolicy policy)
    {
        var definitions = database.Catalog;
        var preparation = policy.PreparationRoutine;
        var stations = definitions
            .SystemPolitics.Where(entry =>
                entry.Value.Security is >= -1 and <= 1
                && !definitions.StationsInSystem(entry.Key).IsEmpty
                && policy.CanWork(definitions, entry.Key)
            )
            .Select(entry => (System: entry.Key, Band: TrafficRules.SecurityBand(entry.Value.Security!.Value)))
            .Where(entry => preparation.Includes(entry.Band))
            .ToDictionary(entry => entry.System, entry => entry.Band);
        using CatalogDbContext catalog = new(database.CatalogPath);
        // Give the two ends of a low/null border the same priority so the first crews can reach one another.
        int BorderPriority(int system) =>
            !preparation.FavorFrontierBorders || stations[system] == TrafficSecurityBand.High
                ? int.MaxValue
                : CapsuleerTrafficRoutes
                    .Neighbours(catalog, system)
                    .Where(next => stations.TryGetValue(next, out var band) && band != TrafficSecurityBand.High && band != stations[system])
                    .Select(next => Math.Min(system, next))
                    .DefaultIfEmpty(int.MaxValue)
                    .Min();

        return new(
            stations
                .Keys.GroupBy(system => stations[system])
                .OrderBy(group => preparation.Order(group.Key))
                .Select(group => new Queue<int>(
                    group
                        .Select(system => (System: system, Region: definitions.Systems[system].RegionId, Border: BorderPriority(system)))
                        .GroupBy(site => site.Region)
                        .SelectMany(region =>
                            region.OrderBy(site => site.Border).ThenBy(site => site.System).Select((site, position) => (site, position))
                        )
                        .OrderBy(entry => entry.position)
                        .ThenBy(entry => entry.site.Border)
                        .ThenBy(entry => entry.site.System)
                        .Select(entry => entry.site.System)
                ))
        );
    }

    private Queue<int>? NextUnvisitedBand(long now)
    {
        // Rotate security bands per founder, but build a local roster before moving deeper into the same band.
        var bands = _unvisitedSystems!;
        for (int remaining = bands.Count; remaining > 0; remaining--)
        {
            var band = bands.Dequeue();
            for (int attempts = band.Count; attempts > 0; attempts--)
            {
                int system = band.Peek();
                if (_completed.ContainsKey(system))
                {
                    band.Dequeue();
                }
                else if (Ready(_systemRetries, system, now))
                {
                    bands.Enqueue(band);
                    return band;
                }
                else
                {
                    band.Enqueue(band.Dequeue());
                }
            }
            if (band.Count > 0)
            {
                bands.Enqueue(band);
            }
        }
        return null;
    }

    private CapsuleerPreparationProgress ReadProgress(IReadOnlyList<int> occupied) =>
        new(
            occupied.Count(_completed.ContainsKey),
            occupied.Count,
            occupied.Sum(system => _completed.GetValueOrDefault(system)) + occupied.Count(_systemRetries.ContainsKey)
        );

    private static bool Ready<T>(Dictionary<T, CapsuleerRetry> retries, T key, long now)
        where T : notnull => !retries.TryGetValue(key, out var retry) || retry.DueTicks <= now;

    private void Defer<T>(Dictionary<T, CapsuleerRetry> retries, T key)
        where T : notnull
    {
        retries[key] = CapsuleerRetry.Next(retries.GetValueOrDefault(key), NowTicks);
    }

    public void Dispose() => _provisioner.Dispose();
}
