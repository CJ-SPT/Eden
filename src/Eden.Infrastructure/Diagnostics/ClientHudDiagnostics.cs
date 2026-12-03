using System.Collections.Frozen;

namespace Eden.Infrastructure.Diagnostics;

public sealed class ClientHudDiagnosticsOptions
{
    public ClientHudDiagnosticsOptions(IReadOnlyList<long>? accountIds) =>
        Accounts = ClientDiagnosticsEnrollment.Validate(accountIds, "HUD diagnostics");

    public IReadOnlySet<long> Accounts { get; }
}

internal static class ClientDiagnosticsEnrollment
{
    internal static IReadOnlySet<long> Validate(IReadOnlyList<long>? accountIds, string name)
    {
        if (
            accountIds is null
            || accountIds.Count > 64
            || accountIds.Any(id => id <= 0)
            || accountIds.Distinct().Count() != accountIds.Count
        )
        {
            throw new InvalidDataException($"List up to 64 distinct positive account IDs for {name}.");
        }
        return accountIds.ToFrozenSet();
    }
}

public sealed record ClientHudDiagnosticsSummary(int Reports, int ModuleTooltipsEnabled, int EmptySlotsShown);

public interface IClientHudDiagnosticsReport
{
    ClientHudDiagnosticsSummary Read();
}

public sealed class ClientHudDiagnostics(ClientHudDiagnosticsOptions options, TimeProvider clock) : IClientHudDiagnosticsReport
{
    private readonly Lock _gate = new();
    private readonly Dictionary<long, Sample> _samples = new();
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    public bool Enrolled(long accountId) => options.Accounts.Contains(accountId);

    public void Record(long accountId, bool moduleTooltips, bool emptySlots)
    {
        if (!Enrolled(accountId))
        {
            return;
        }
        lock (_gate)
        {
            var now = clock.GetUtcNow();
            Prune(now);
            _samples[accountId] = new(moduleTooltips, emptySlots, now + Retention);
        }
    }

    public ClientHudDiagnosticsSummary Read()
    {
        lock (_gate)
        {
            Prune(clock.GetUtcNow());
            return new(
                _samples.Count,
                _samples.Values.Count(sample => sample.ModuleTooltips),
                _samples.Values.Count(sample => sample.EmptySlots)
            );
        }
    }

    private void Prune(DateTimeOffset now)
    {
        foreach (var (account, sample) in _samples)
        {
            if (sample.ExpiresAt <= now)
            {
                _samples.Remove(account);
            }
        }
    }

    private sealed record Sample(bool ModuleTooltips, bool EmptySlots, DateTimeOffset ExpiresAt);
}
