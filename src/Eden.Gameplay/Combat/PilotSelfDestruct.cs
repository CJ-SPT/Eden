namespace Eden.Gameplay.Combat;

public interface IPilotSelfDestruct
{
    bool Complete(long pilotId, long shipId, int systemId);
}
