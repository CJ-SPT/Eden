using Eden.Gameplay.Agents;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;

namespace Eden.Server.Maintenance;

[Injectable(InjectionType.Singleton)]
internal sealed class ResearchInvitationMaintenance(
    IResearchInvitationTicks invitations,
    TimeProvider clock,
    IPilotOperationScope? operations = null
) : IDisposable
{
    private static readonly TimeSpan s_interval = TimeSpan.FromMinutes(1);
    private Task _loop = Task.CompletedTask;
    private PeriodicTimer? _timer;

    internal void Start()
    {
        if (_timer is null)
        {
            Advance();
            _timer = new PeriodicTimer(s_interval, clock);
            _loop = Run(_timer);
        }
    }

    private async Task Run(PeriodicTimer timer)
    {
        while (await timer.WaitForNextTickAsync().ConfigureAwait(false))
        {
            Advance();
        }
    }

    private void Advance()
    {
        try
        {
            using var operation = operations?.Begin();
            invitations.Advance();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Research mission invitation delivery failed and will retry: {error}");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _loop.GetAwaiter().GetResult();
    }
}
