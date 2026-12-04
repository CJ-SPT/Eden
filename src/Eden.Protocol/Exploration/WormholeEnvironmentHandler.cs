using Eden.Gameplay.Docking;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Sovereignty;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Exploration;

[Injectable(InjectionType.Scoped)]
internal sealed class WormholeEnvironmentHandler(IWormholeEnvironments environments, ISovereigntyStability? stability = null)
{
    private IReadOnlyList<WormholeSystemEffect> _current = [];
    private SovereigntyStabilityEffect? _fittedStability;
    private SovereigntyStabilityEffect? _presentedStability;
    private IReadOnlyList<WormholeSystemEffect> _stabilityEffects = [];

    internal IReadOnlyList<WormholeSystemEffect> Read(DockedPilot pilot)
    {
        var effects = Effects(pilot, Stability(pilot));
        // The pinned client replaces its effect dictionary only for a nonempty GetAllInfo payload.
        if (effects.Count > 0)
        {
            _current = effects;
        }
        return effects;
    }

    internal bool Advance(PilotCallContext context)
    {
        var pilot = context.Pilot;
        var current = Stability(pilot);
        bool fitChanged = pilot.Position is not null && _fittedStability != current;
        _fittedStability = current;
        var effects = Effects(pilot, current);
        if (ReferenceEquals(_current, effects))
        {
            return fitChanged;
        }
        foreach (var stopped in _current.Except(effects))
        {
            context.Notifications.Add(new WormholeEffectStopped(stopped));
        }
        foreach (var started in effects.Except(_current))
        {
            context.Notifications.Add(new WormholeEffectStarted(started));
        }
        _current = effects;
        return fitChanged;
    }

    private SovereigntyStabilityEffect? Stability(DockedPilot pilot) => pilot.Position is null ? null : stability?.Read(pilot.SystemId);

    private IReadOnlyList<WormholeSystemEffect> Effects(DockedPilot pilot, SovereigntyStabilityEffect? current)
    {
        if (pilot.Position is null)
        {
            return [];
        }
        if (current is null)
        {
            return environments.Effects(pilot.SystemId);
        }
        if (_presentedStability != current)
        {
            _presentedStability = current;
            _stabilityEffects = SovereigntyStabilityRules
                .Effects(current.Generator)
                .Select(effect => new WormholeSystemEffect((int)effect, current.HubId, (int)current.Generator))
                .ToArray();
        }
        return _stabilityEffects;
    }
}

internal sealed record WormholeEffectStarted(WormholeSystemEffect Effect) : PilotNotification("OnSystemWideEffectStart")
{
    public override object?[] Arguments => [Effect.EffectId, Effect.SourceItemId, Effect.SourceTypeId];
}

internal sealed record WormholeEffectStopped(WormholeSystemEffect Effect) : PilotNotification("OnSystemWideEffectStop")
{
    public override object?[] Arguments => [Effect.EffectId, Effect.SourceItemId, Effect.SourceTypeId];
}

internal sealed record WormholeEffectsWire(IReadOnlyList<WormholeSystemEffect> Effects) : BlueModel
{
    public override object ToBlue() =>
        new BlueDictionary(
            Effects
                .GroupBy(e => new { e.SourceItemId, e.SourceTypeId })
                .Select(group =>
                    (
                        (object?)new object?[] { group.Key.SourceItemId, group.Key.SourceTypeId },
                        (object?)new BlueConstructor("__builtin__.set", [group.Select(e => (object?)(long)e.EffectId).ToList()])
                    )
                )
                .ToArray()
        );
}
