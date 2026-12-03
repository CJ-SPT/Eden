using Eden.Gameplay.Repair;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Flight;

namespace Eden.Protocol.Repair;

[Injectable(InjectionType.Singleton)]
internal sealed class RemoteRepairSignal(SharedSpace space, ITournamentCombatTelemetry? tournament = null) : IRemoteRepairEvents
{
    internal event Action<RemoteRepairApplied>? Applied;

    public void Publish(RemoteRepairApplied repair)
    {
        tournament?.Repair(repair);
        space.ApplyDamage(repair.Health);
        Applied?.Invoke(repair);
    }
}
