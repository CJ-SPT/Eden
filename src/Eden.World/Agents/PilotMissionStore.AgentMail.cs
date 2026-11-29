using Eden.Gameplay.Mail;
using Eden.World.Mail;
using Eden.World.Runtime.Economy;

namespace Eden.World.Agents;

internal sealed partial class PilotMissionStore
{
    private static void SendAgentMail(WorldAction world, long pilotId, long agentId, long now, string subject, string body) =>
        PilotMailStore.Deliver(
            world,
            new(agentId, null, new MailDraft([pilotId], subject, body, null, null), [pilotId], now, Automated: true),
            Guid.Empty
        );
}
