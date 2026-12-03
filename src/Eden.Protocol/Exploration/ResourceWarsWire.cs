using Eden.Gameplay.Exploration;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable(InjectionType.Scoped)]
internal sealed class ResourceWarsMonitor(IResourceWarsExpeditions expeditions)
{
    private long _pilot;
    private ResourceWarsRun? _seen;

    internal void Advance(PilotCallContext context)
    {
        var pilot = context.Flight.ResourceWarsPilot;
        if (_pilot != pilot.PilotId)
        {
            _pilot = pilot.PilotId;
            _seen = null;
        }
        var latest = expeditions.Observe(pilot, context.Flight.TakeResourceWarsArrival(), _seen?.Id);
        if (latest?.FinishedAt is not null && _seen is { } finished)
        {
            Progress(context, finished, latest);
            bool victory = latest.Delivered >= ResourceWarsRules.OreTarget;
            var member = latest.Participants.GetValueOrDefault(pilot.PilotId);
            if (!victory || member is { Delivered: > 0 })
            {
                context.Notifications.Add(new ResourceWarsCompleted(latest, victory, member?.StandingGain ?? 0));
            }
            else
            {
                context.Notifications.Add(new ResourceWarsExited(latest.Id));
            }
            _seen = null;
            return;
        }
        if (_seen is { } previous && previous.Id != latest?.Id)
        {
            context.Notifications.Add(new ResourceWarsExited(previous.Id));
        }
        if (latest is not null)
        {
            if (_seen is not { } seen || seen.Id != latest.Id)
            {
                context.Notifications.Add(new ResourceWarsEntered(latest));
            }
            else
            {
                Progress(context, seen, latest);
            }
        }
        _seen = latest;
    }

    private static void Progress(PilotCallContext context, ResourceWarsRun previous, ResourceWarsRun current)
    {
        long hauler = ResourceWarsRules.HaulerId(current.Id);
        if (previous.Delivered != current.Delivered)
        {
            context.Notifications.Add(new ResourceWarsHaulerProgress(hauler, current.LastDelivery, current.Delivered, current.LastHauler));
            if (current.Delivered >= ResourceWarsRules.OreTarget)
            {
                context.Notifications.Add(new ResourceWarsHaulerFull(hauler));
            }
        }
        if (current.PirateDestroyed && !previous.PirateDestroyed)
        {
            context.Notifications.Add(new ResourceWarsPirateDestroyed());
        }
    }
}

internal sealed record ResourceWarsEntered(ResourceWarsRun Run) : PilotNotification("OnRWDungeonEntered")
{
    // Build 3662168 rwservice.HaulerProgress expects quantity, capacity, state.
    private const int AvailableHauler = 1;

    public override object?[] Arguments =>
        [
            Run.Id,
            Run.StartedAt,
            ResourceWarsRules.Duration,
            ResourceWarsRules.OreTarget,
            new List<object?>
            {
                new object[]
                {
                    ResourceWarsRules.HaulerId(Run.Id),
                    new object[] { Run.Delivered, ResourceWarsRules.OreTarget, AvailableHauler },
                },
            },
            Run.PirateDestroyed ? 1 : 0,
            ResourceWarsExited.Asteroids(Run.Id),
        ];
}

internal sealed record ResourceWarsExited(long InstanceId) : PilotNotification("OnRWDungeonExited")
{
    internal static BlueList<long> Asteroids(long instance) =>
        new(Enumerable.Range(0, ResourceWarsRules.RockCount).Select(index => ResourceWarsRules.AsteroidId(instance, index)).ToArray());

    public override object?[] Arguments => [InstanceId, Asteroids(InstanceId)];
}

internal sealed record ResourceWarsHaulerProgress(long HaulerId, long Quantity, long Total, long PilotId)
    : PilotNotification("OnHaulerQuantityChanged")
{
    public override object?[] Arguments => [HaulerId, Quantity, Total, PilotId, ResourceWarsRules.OreType];
}

internal sealed record ResourceWarsHaulerFull(long HaulerId) : PilotNotification("OnHaulerFull")
{
    public override object?[] Arguments => [HaulerId];
}

internal sealed record ResourceWarsPirateDestroyed() : PilotNotification("OnRWPirateDestroyed")
{
    public override object?[] Arguments => [1];
}

internal sealed record ResourceWarsCompleted(ResourceWarsRun Run, bool Victory, double Standing)
    : PilotNotification(Victory ? "OnRWDungeonCompletedWithRewards" : "OnRWDungeonCompletedWithoutRewards")
{
    public override object?[] Arguments =>
        [Run.Id, Victory, new ResourceWarsCompletion(Run.FinishedAt!.Value - Run.StartedAt!.Value, Victory, Standing)];
}

internal sealed record ResourceWarsCompletion(long Time, bool Victory, double Standing) : BlueModel
{
    public override object ToBlue() =>
        new Dictionary<string, object?>
        {
            ["faction"] = ResourceWarsRules.FactionId,
            ["tier"] = 1,
            ["rewardLevel"] = 1,
            ["iskReward"] = Victory ? ResourceWarsRules.IskReward : 0,
            ["lpReward"] = Victory ? ResourceWarsRules.LoyaltyReward : 0,
            ["standingsIncrease"] = Standing,
            ["completionTimeSeconds"] = Time / (double)TimeSpan.TicksPerSecond,
            ["timeLimitSeconds"] = ResourceWarsRules.Duration / TimeSpan.TicksPerSecond,
        };
}
