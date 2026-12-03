using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Characters;
using Eden.Protocol.Docking;
using Eden.Protocol.Flight;
using Eden.Protocol.Market;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Skills;

namespace Eden.Protocol.Combat;

[Injectable(InjectionType.Scoped)]
internal sealed class PilotDamageMonitor(
    PilotDamageSignal signal,
    ShipLossCoordinator loss,
    CharacterInteractionHistoryHandler history,
    TimeProvider clock,
    ImplantHandler implants,
    BoosterHandler boosters,
    PilotBrain brain
) : IDisposable
{
    private const int MaximumPendingMessages = 512;
    private readonly Queue<PilotDamage> _pending = new();
    private long _pilotId;

    internal void Enter(PilotCallContext context)
    {
        if (_pilotId != context.Pilot.PilotId)
        {
            Dispose();
            lock (_pending)
            {
                _pilotId = context.Pilot.PilotId;
            }
            signal.Applied += Receive;
        }
        implants.Enter(context);
    }

    private void Receive(PilotDamage damage)
    {
        lock (_pending)
        {
            if (_pilotId == 0 || damage.PilotId != _pilotId && damage.Cause != PilotDamageCause.SelfDestruct)
            {
                return;
            }
            if (_pending.Count == MaximumPendingMessages)
            {
                _pending.Dequeue();
            }
            _pending.Enqueue(damage);
        }
    }

    internal void Advance(PilotCallContext context)
    {
        PilotDamage[] pending;
        lock (_pending)
        {
            pending = _pending.ToArray();
            _pending.Clear();
        }
        // Never hold the inbox lock while loss handling enters world persistence.
        foreach (var damage in pending)
        {
            var health = damage.Health;
            if (!context.Selected)
            {
                continue;
            }
            if (damage.PilotId != context.Pilot.PilotId)
            {
                if (damage.Cause == PilotDamageCause.SelfDestruct)
                {
                    context.Flight.NotifyPeerSelfDestructLoss(health.ShipId);
                }
                continue;
            }
            if (health.ShipId != context.Pilot.ShipId)
            {
                continue;
            }
            if (damage.Cause == PilotDamageCause.SelfDestruct)
            {
                context.NotificationsBeforeFlight.Add(new SelfDestructMessage(SelfDestructNotice.Completed, context.Pilot.ShipTypeId));
            }
            else
            {
                context.NotificationsBeforeFlight.Add(new DamageMessageNotification(new PilotIncomingCombatMessage(damage)));
            }
            context.Flight.NotifyHealth(health);
            context.Notifications.Add(
                new ModuleAttributesChanged([
                    Attribute(DogmaAttributeId.ShieldCharge, health.Remaining.Shield),
                    Attribute(DogmaAttributeId.ArmorDamage, health.Defense.Armor - health.Remaining.Armor),
                    Attribute(DogmaAttributeId.Damage, health.Defense.Structure - health.Remaining.Structure),
                ])
            );
            if (damage.Capsule is { } capsule)
            {
                bool podLoss = context.Pilot.ShipGroupId == FleetDefinitions.CapsuleGroup;
                if (podLoss)
                {
                    context.NotificationsBeforeFlight.Add(new PlayerPodDeathNotification());
                }
                foreach (var change in damage.InventoryChanges)
                {
                    InventoryChangesWire.NotifyItemChange(context, change);
                }
                if (damage.Cause != PilotDamageCause.SelfDestruct || damage.AttackerId != 0)
                {
                    history.NotifyDestruction(context);
                }
                if (damage.Insurance is { } payout)
                {
                    context.Notifications.Add(
                        new AccountBalanceChanged(context.Pilot.PilotId, payout.BalanceCents / (double)MarketDefinitions.CentsPerIsk)
                    );
                }
                loss.Replace(context, capsule);
                if (podLoss)
                {
                    if (capsule.Position is not null)
                    {
                        context.Flight.Snapshot();
                    }
                    implants.Refresh(context);
                    boosters.ObserveCloneChange(context);
                    context.Notifications.Add(new ServerBrainUpdated(brain.Update(capsule.PilotId, capsule.ShipId)));
                    context.Notifications.Add(new JumpCloneCacheInvalidated());
                }
            }
        }

        ModuleAttributeChange Attribute(DogmaAttributeId attribute, double value) =>
            new(
                context.Pilot.PilotId,
                new DogmaItemKey.Item(context.Pilot.ShipId),
                attribute,
                clock.GetUtcNow().UtcDateTime.ToFileTimeUtc(),
                value
            );
    }

    public void Dispose()
    {
        signal.Applied -= Receive;
        lock (_pending)
        {
            _pilotId = 0;
            _pending.Clear();
        }
    }
}

internal sealed record PlayerPodDeathNotification() : PilotNotification("OnPlayerPodDeath")
{
    public override object?[] Arguments => [];
}

internal sealed record PlayerPodRespawnNotification() : PilotNotification("OnPlayerPodRespawn")
{
    public override object?[] Arguments => [];
}
