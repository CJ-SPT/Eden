namespace Eden.Gameplay.Exploration;

public enum AgencyActivityKind
{
    Homefront,
    PirateInsurgency,
    PirateIceHeist,
    Triglavian,
}

public interface IAgencyActivities
{
    IReadOnlyList<AnomalySystemSites> Directory(AgencyActivityKind kind);
}

public interface IAgencyActivitySimulation
{
    void Advance(long now);
}
