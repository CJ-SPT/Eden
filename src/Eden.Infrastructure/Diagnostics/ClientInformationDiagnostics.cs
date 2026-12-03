namespace Eden.Infrastructure.Diagnostics;

public sealed class ClientInformationDiagnosticsOptions
{
    public ClientInformationDiagnosticsOptions(IReadOnlyList<long>? accountIds) =>
        Accounts = ClientDiagnosticsEnrollment.Validate(accountIds, "Information Gathering diagnostics");

    public IReadOnlySet<long> Accounts { get; }
}

public enum ClientSettingsStartupLatency
{
    Under100Milliseconds,
    From100Through499Milliseconds,
    From500Through1999Milliseconds,
    AtLeast2000Milliseconds,
}

public sealed record ClientInformationDiagnosticsSummary(
    int Reports,
    int Under100Milliseconds,
    int From100Through499Milliseconds,
    int From500Through1999Milliseconds,
    int AtLeast2000Milliseconds
);

public interface IClientInformationDiagnosticsReport
{
    ClientInformationDiagnosticsSummary Read();
}

public sealed class ClientInformationDiagnostics(ClientInformationDiagnosticsOptions options, TimeProvider clock)
    : IClientInformationDiagnosticsReport
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(1);
    private readonly Lock _gate = new();
    private readonly Dictionary<long, Sample> _samples = [];

    public bool Enrolled(long accountId) => options.Accounts.Contains(accountId);

    public void Record(long accountId, long sessionId, ClientSettingsStartupLatency latency)
    {
        if (!Enrolled(accountId))
        {
            return;
        }
        lock (_gate)
        {
            DateTimeOffset now = clock.GetUtcNow();
            Prune(now);
            if (!_samples.TryGetValue(accountId, out var previous) || previous.SessionId < sessionId)
            {
                _samples[accountId] = new(sessionId, latency, now + Retention);
            }
        }
    }

    public ClientInformationDiagnosticsSummary Read()
    {
        lock (_gate)
        {
            Prune(clock.GetUtcNow());
            return new(
                _samples.Count,
                Count(ClientSettingsStartupLatency.Under100Milliseconds),
                Count(ClientSettingsStartupLatency.From100Through499Milliseconds),
                Count(ClientSettingsStartupLatency.From500Through1999Milliseconds),
                Count(ClientSettingsStartupLatency.AtLeast2000Milliseconds)
            );
        }
    }

    private int Count(ClientSettingsStartupLatency latency) => _samples.Values.Count(sample => sample.Latency == latency);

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

    private sealed record Sample(long SessionId, ClientSettingsStartupLatency Latency, DateTimeOffset ExpiresAt);
}
