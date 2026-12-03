using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Data.World.Redemption;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Redemption;

[Injectable(InjectionType.Singleton)]
internal sealed class AccountLoginMilestoneStore(WorldDatabase database, TimeProvider clock) : IAccountLoginMilestone
{
    private sealed record LoginLease(long SessionId, long Since);

    // The resident owner serializes leases and progress. Only accumulated playtime is durable.
    private readonly Dictionary<long, LoginLease> _active = [];

    public LoginMilestoneProgress? Start(long accountId, long pilotId, long sessionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (world.Pilots.Find(pilotId)?.AccountId != accountId)
        {
            throw new InvalidDataException("Select a pilot on your account to begin the login milestone.");
        }
        var row = world.Set<SavedLoginMilestone>().Find(accountId) ?? world.Add(new SavedLoginMilestone { AccountId = accountId }).Entity;
        if (row.ClaimedAt is not null)
        {
            return null;
        }
        long now = clock.GetTimestamp();
        if (_active.GetValueOrDefault(accountId) is { } previous)
        {
            Accrue(row, previous, now);
        }
        world.Commit();
        _active[accountId] = new(sessionId, now);
        return Progress(row, now);
    }

    public LoginMilestoneProgress? Advance(long accountId, long sessionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return null;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        if (
            _active.GetValueOrDefault(accountId) is not { } active
            || active.SessionId != sessionId
            || world.Set<SavedLoginMilestone>().Find(accountId) is not { ClaimedAt: null } row
        )
        {
            return null;
        }
        long now = clock.GetTimestamp();
        Accrue(row, active, now);
        world.Commit();
        _active[accountId] = active with { Since = now };
        return Progress(row, now);
    }

    public void Leave(long accountId, long sessionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return;
        }
        using var world = live.Economy.Begin(TransactionParticipants.None);
        if (_active.GetValueOrDefault(accountId) is not { } active || active.SessionId != sessionId)
        {
            return;
        }
        if (world.Set<SavedLoginMilestone>().Find(accountId) is { ClaimedAt: null } row)
        {
            Accrue(row, active, clock.GetTimestamp());
            world.Commit();
        }
        _active.Remove(accountId);
    }

    public bool Claim(long accountId, long pilotId, long sessionId)
    {
        if (LiveWorld.Find(database.Path) is not { } live)
        {
            return false;
        }
        using var world = live.Economy.Begin(new(pilots: [pilotId]));
        if (
            world.Pilots.Find(pilotId)?.AccountId != accountId
            || world.Set<SavedLoginMilestone>().Find(accountId) is not { ClaimedAt: null } row
        )
        {
            return false;
        }
        if (_active.GetValueOrDefault(accountId) is { } active)
        {
            if (active.SessionId != sessionId)
            {
                return false;
            }
            Accrue(row, active, clock.GetTimestamp());
        }
        if (row.OnlineTicks < LoginMilestone.Duration)
        {
            return false;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        const long reward = LoginMilestone.RewardIsk * MarketDefinitions.CentsPerIsk;
        var wallet = world.Set<PilotWallet>().Find(pilotId) ?? world.Add(new PilotWallet { PilotId = pilotId }).Entity;
        wallet.Cents = checked(wallet.Cents + reward);
        world.Add(
            new SavedServicePayment
            {
                PilotId = pilotId,
                CounterpartyId = MarketDefinitions.SccCorporationId,
                ContextId = LoginMilestone.Id,
                Kind = WalletEntryType.LoginMilestoneReward,
                Time = now,
                AmountCents = reward,
                BalanceCents = wallet.Cents,
            }
        );
        row.ClaimedAt = now;
        world.Commit();
        _active.Remove(accountId);
        return true;
    }

    internal void Checkpoint(ResidentEconomy economy)
    {
        if (_active.Count == 0)
        {
            return;
        }
        using var world = economy.Begin(TransactionParticipants.None);
        long now = clock.GetTimestamp();
        foreach (var (account, active) in _active)
        {
            if (world.Set<SavedLoginMilestone>().Find(account) is { ClaimedAt: null } row)
            {
                Accrue(row, active, now);
                world.AfterCommit(() => _active[account] = active with { Since = now });
            }
            else
            {
                world.AfterCommit(() => _active.Remove(account));
            }
        }
        world.Commit();
    }

    private void Accrue(SavedLoginMilestone row, LoginLease active, long now) =>
        row.OnlineTicks += Math.Min(LoginMilestone.Duration - row.OnlineTicks, Math.Max(0, clock.GetElapsedTime(active.Since, now).Ticks));

    private static LoginMilestoneProgress Progress(SavedLoginMilestone row, long now) =>
        new(LoginMilestone.Duration - row.OnlineTicks, now);
}
