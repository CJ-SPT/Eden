using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Tournaments;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Flight;

namespace Eden.Protocol.Combat;

[Injectable(InjectionType.Singleton)]
internal sealed class PilotDamageSignal(SharedSpace space, ITournamentCombatTelemetry? tournament = null) : IPilotDamageEvents
{
    internal event Action<PilotDamage>? Applied;

    public void Publish(PilotDamage damage)
    {
        tournament?.Damage(damage);
        space.ApplyDamage(damage.Health);
        Applied?.Invoke(damage);
    }
}
