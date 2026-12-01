using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;

namespace Eden.World.Propulsion;

internal static class WebificationPersistence
{
    internal static ElectronicWarfareContact Contact(SavedWebification web)
    {
        NpcEwarPower power = new(WebPercent: web.SpeedFactor);
        var module = new ElectronicWarfareModule(
            web.ProbeId,
            InterdictionRules.WebificationProbe,
            DogmaEffect.NpcWebifier,
            NpcEwarKind.Webifying,
            (web.ExpiresAt - web.StartedAt) / (double)TimeSpan.TicksPerMillisecond,
            0,
            web.Radius,
            0,
            power
        );
        return new(web.PilotId, web.SourceShipId, module, new(web.TargetId, web.TargetKind), power, web.StartedAt, web.ExpiresAt);
    }
}
