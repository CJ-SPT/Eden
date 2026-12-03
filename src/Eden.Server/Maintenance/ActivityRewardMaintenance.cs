using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Structures;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Diagnostics;
using Eden.Infrastructure.Operations;
using Eden.Infrastructure.Registration;

namespace Eden.Server.Maintenance;

[Injectable(InjectionType.Singleton)]
internal sealed class ActivityRewardMaintenance(
    IActivityRewardTicks rewards,
    TimeProvider clock,
    IPilotOperationScope? operations = null,
    IEncounterSurveillance? ess = null,
    IHostedTournaments? tournaments = null,
    IResourceWarsExpeditions? resourceWars = null,
    IStarbaseTowers? starbases = null,
    IStarbaseSentries? sentries = null,
    IAnalysisBeacons? analysisBeacons = null
) : IDisposable
{
    private Task _loop = Task.CompletedTask;
    private PeriodicTimer? _timer;

    internal void Start()
    {
        if (_timer is null)
        {
            Advance();
            _timer = new PeriodicTimer(TimeSpan.FromSeconds(1), clock);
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
            ess?.AdvanceReservePulses();
            rewards.Advance();
            ess?.AdvanceAutopay();
            analysisBeacons?.Advance();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Activity reward settlement failed and will retry: {error}");
        }
        try
        {
            using var operation = operations?.Begin();
            tournaments?.Advance();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Tournament deadline settlement failed and will retry: {error}");
        }
        try
        {
            using var operation = operations?.Begin();
            resourceWars?.Advance();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Resource Wars deadline settlement failed and will retry: {error}");
        }
        try
        {
            using var operation = operations?.Begin();
            starbases?.AdvanceFuel();
            sentries?.Advance();
        }
        catch (Exception error)
        {
            ServerLog.Console.Error($"Control tower settlement failed and will retry: {error}");
        }
    }

    public void Dispose()
    {
        _timer?.Dispose();
        _loop.GetAwaiter().GetResult();
    }
}
