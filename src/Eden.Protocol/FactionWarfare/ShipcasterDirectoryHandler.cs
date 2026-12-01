using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.Protocol.PilotSessions;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.FactionWarfare;

[Injectable]
internal sealed class ShipcasterDirectoryHandler(IWarzoneShipcasters shipcasters, ISystemObjects systems) : ISelectedPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object?[] args,
        Dictionary<string, object?>? keywords = null
    )
    {
        try
        {
            return (service, method) switch
            {
                ("shipCasterLandingPadMgr", "GetFactionLandingPads") => Reply(args, keywords, true),
                ("shipCasterLandingPadMgr", "GetAllLandingPads") => Reply(args, keywords, false),
                ("shipCasterLauncherMgr", "GetFactionsWithShipcaster") when args.Length == 0 && keywords is not { Count: > 0 } =>
                    new ShipcasterFactionsReply(shipcasters.Factions()),
                ("shipCasterLauncherMgr", "GetFactionsWithShipcaster") => InvalidDirectory(),
                ("shipcasterTravelMgr", "CmdJumpThroughShipcaster") => Jump(context, args, keywords),
                _ => PilotCallResult.Unsupported,
            };
        }
        catch (InvalidDataException error)
        {
            return new PilotCallResult.Failure(error.Message);
        }
    }

    private PilotCallResult Reply(object?[] args, Dictionary<string, object?>? keywords, bool factionRequested)
    {
        return (factionRequested, args) switch
        {
            (true, [long faction and > 0 and <= int.MaxValue]) when keywords is not { Count: > 0 } => LandingPads((MilitiaFaction)faction),
            (false, []) when keywords is not { Count: > 0 } => LandingPads(null),
            _ => InvalidDirectory(),
        };
    }

    private BlueList<LandingPadReply> LandingPads(MilitiaFaction? faction) =>
        new(shipcasters.LandingPads(faction).Select(pad => new LandingPadReply(pad)).ToArray());

    private static PilotCallResult.Failure InvalidDirectory() => new("Invalid shipcaster directory arguments.");

    private PilotCallResult Jump(PilotCallContext context, object?[] args, Dictionary<string, object?>? keywords)
    {
        if (args is not [long launcher and > 0, long system and > 0 and <= int.MaxValue, long pad and > 0] || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Invalid shipcaster jump arguments.");
        }
        context.Flight.StartShipcaster(shipcasters, new(launcher, (int)system, pad), systems);
        return PilotCallResult.None;
    }

    private sealed record LandingPadReply(ShipcasterLandingPad Pad) : BlueModel
    {
        public override object ToBlue() =>
            new BlueConstructor(
                BlueConstructor.ShipcasterLandingPadClass,
                [Pad.Id, Pad.SystemId, (int)Pad.Faction, true, Pad.LinkedAt, Pad.Disrupted]
            );
    }

    private sealed record ShipcasterFactionsReply(IReadOnlyList<MilitiaFaction> Factions) : BlueModel
    {
        public override object ToBlue() => Factions.Select(faction => (object?)(int)faction).ToList();
    }
}
