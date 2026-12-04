using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Protocol.PilotSessions;

namespace Eden.Protocol.Propulsion;

internal static class TackleWire
{
    internal static string Ewar(DogmaEffect effect) =>
        effect switch
        {
            DogmaEffect.StasisWebifier or DogmaEffect.StructureStasisWebifier => "webify",
            DogmaEffect.WarpDisruptor or DogmaEffect.FocusedWarpDisruption or DogmaEffect.AutomaticStructureWarpScramble => "warpScrambler",
            DogmaEffect.WarpScrambler or DogmaEffect.FocusedWarpScrambling or DogmaEffect.StructureWarpDisruptor => "warpScramblerMWD",
            _ => throw new InvalidDataException("Unsupported incoming tackle effect."),
        };

    internal static DogmaEffect? Effect(string? name) =>
        name switch
        {
            "remoteWebifierFalloff" => DogmaEffect.StasisWebifier,
            "warpDisrupt" => DogmaEffect.WarpDisruptor,
            "warpScrambleBlockMWDWithNPCEffect" => DogmaEffect.WarpScrambler,
            "warpCoreStabilizerActive" => DogmaEffect.WarpCoreStabilizer,
            _ => null,
        };

    internal static string Graphic(DogmaEffect effect) =>
        effect switch
        {
            DogmaEffect.StasisWebifier => "effects.ModifyTargetSpeed",
            DogmaEffect.WarpDisruptor or DogmaEffect.FocusedWarpDisruption => "effects.WarpDisrupt",
            DogmaEffect.WarpScrambler or DogmaEffect.FocusedWarpScrambling or DogmaEffect.AutomaticStructureWarpScramble =>
                "effects.WarpScramble",
            DogmaEffect.WarpCoreStabilizer => "effects.Invulnerability",
            _ => throw new InvalidDataException("Unsupported tackle graphic."),
        };
}

// Pinned tactical.OnEwarStart/End take source, module, target and the
// buffBarConst slot name, rather than the effect's name or graphic GUID.
internal sealed record TackleEwarChanged(TackleEffect Effect, bool Active) : PilotNotification(Active ? "OnEwarStart" : "OnEwarEnd")
{
    public override object?[] Arguments =>
        [Effect.SourceShipId, Effect.Module.ItemId, Effect.Target.Id, TackleWire.Ewar(Effect.Module.Effect)];
}
