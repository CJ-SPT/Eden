using Eden.Gameplay.Chat;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Registration;

namespace Eden.Server.Maintenance;

[Injectable(InjectionType.Singleton)]
internal sealed class PlayerReportMaintenance(IPlayerAbuseReportInbox reports, TimeProvider clock) : IDisposable
{
    private Task _loop = Task.CompletedTask;
    private PeriodicTimer? _timer;

    internal void Start()
    {
        if (_timer is null)
        {
            Prune();
            _timer = new PeriodicTimer(TimeSpan.FromHours(1), clock);
            _loop = Run(_timer);
        }
    }

    private async Task Run(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
        {
            Prune();
        }
    }

    private void Prune()
    {
        try
        {
            reports.PruneExpired();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Player report retention failed and will retry ({error.GetType().Name}).");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _loop.GetAwaiter().GetResult();
    }
}
