using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.PilotSessions;

[Injectable]
internal sealed class CharacterLogoffHandler(
    IPilotLookup pilots,
    PilotUpdateCoordinator updates,
    Eden.Protocol.Exploration.AbyssalPlaytestHandler? abyssalPlaytest = null
) : IPilotCallHandler
{
    public PilotCallResult Call(
        PilotCallContext context,
        string service,
        string method,
        object? arguments,
        Dictionary<string, object?>? keywords
    )
    {
        if (service != "userSvc" || method != "UserLogOffCharacter")
        {
            return PilotCallResult.Unsupported;
        }
        if (arguments is not object?[] { Length: 0 } || keywords is { Count: > 0 })
        {
            return new PilotCallResult.Failure("Character logoff does not accept arguments.");
        }
        if (!context.Selected)
        {
            return false;
        }
        abyssalPlaytest?.Advance(context, disconnect: true);
        updates.Leave(context);
        context.LogOff();
        context.Roster = pilots.ListPilots(context.AccountId);
        return new CharacterLogoffReply();
    }
}

internal sealed record CharacterLogoffReply : BlueModel
{
    // GameUI.LogOffCharacter only resets the client session after a truthy reply.
    public override object ToBlue() => true;
}
