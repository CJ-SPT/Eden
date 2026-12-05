using Eden.Data.World.Capsuleers;
using Eden.Data.World.Docking;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Protocol.Combat;
using Eden.World.Capsuleers;
using Eden.World.Runtime;
using Eden.World.Storage;
using Microsoft.Extensions.DependencyInjection;

namespace Eden.Protocol.Tests.Combat;

internal sealed class ReplayEngagementPairs
{
    private static readonly long QuietPeriod = TimeSpan.FromMinutes(1).Ticks;
    private readonly Dictionary<(int System, long First, long Second), long> _lastHits = [];

    internal bool Begins(int system, long attacker, long victim, long elapsed)
    {
        var pair = (system, Math.Min(attacker, victim), Math.Max(attacker, victim));
        bool first = !_lastHits.TryGetValue(pair, out long previous) || elapsed - previous >= QuietPeriod;
        _lastHits[pair] = Math.Max(previous, elapsed);
        return first;
    }
}

// Both replays keep observer locations fixed throughout the measured combat window.
internal sealed class ReplayBotEngagements : IDisposable
{
    private readonly LiveWorld _live;
    private readonly WorldDatabase _database;
    private readonly PilotDamageSignal _damage;
    private readonly HashSet<int> _observed;
    private readonly ReplayEngagementPairs _pairs = new();
    private readonly Lock _gate = new();
    private long _confirmed;
    private long _offscreen;
    private long _nullsec;

    internal ReplayBotEngagements(IServiceProvider services, LiveWorld live)
    {
        _live = live;
        _database = services.GetRequiredService<WorldDatabase>();
        _observed = services.GetRequiredService<IHumanPresence>().Read().ActiveSystems.ToHashSet();
        _damage = services.GetRequiredService<PilotDamageSignal>();
        _damage.Applied += OnDamage;
    }

    internal (long Confirmed, long Offscreen, long Nullsec) Read()
    {
        lock (_gate)
        {
            return (_confirmed, _offscreen, _nullsec);
        }
    }

    private void OnDamage(PilotDamage hit)
    {
        if (
            hit.Applied <= 0
            || hit.Cause != PilotDamageCause.Combat
            || hit.AttackerId == hit.PilotId
            || _live.Economy.Peek<SavedCapsuleerAgent>(hit.AttackerId) is null
            || _live.Economy.Peek<SavedCapsuleerAgent>(hit.PilotId) is null
        )
        {
            return;
        }
        int? system = _live.KnownShipSystem(hit.Health.ShipId) ?? _live.Economy.Peek<FlightPosition>(hit.Health.ShipId)?.SystemId;
        if (system is not int located || _live.CapsuleerActivity.ReadElapsed() is not long elapsed)
        {
            return;
        }
        lock (_gate)
        {
            if (_pairs.Begins(located, hit.AttackerId, hit.PilotId, elapsed))
            {
                _confirmed++;
                if (CapsuleerTrafficRoutes.IsNullsec(_database.Catalog, located))
                {
                    _nullsec++;
                }
                if (!_observed.Contains(located))
                {
                    _offscreen++;
                }
            }
        }
    }

    public void Dispose() => _damage.Applied -= OnDamage;
}
