namespace Eden.Gameplay.Agents;

public sealed record MissionExpired(long PilotId, long AgentId, bool EpicArc, bool Research);

public interface IMissionExpiryEvents
{
    void Publish(MissionExpired expiry);
}

public interface IMissionExpiryTicks
{
    void Advance();
}
