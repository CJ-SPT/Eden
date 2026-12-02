namespace Eden.Gameplay.Exploration;

public sealed record AgencySystemCount(int SystemId, int Count);

public sealed record AgencyIceDirectory(IReadOnlyList<AnomalySystemSites> Known, IReadOnlyList<AgencySystemCount> Available);

public sealed record AgencyOreDirectory(IReadOnlyList<AnomalySystemSites> Known, IReadOnlyList<AgencySystemCount> Available);

public interface IAgencyDirectory
{
    AgencyIceDirectory Ice(long now);
    AgencyOreDirectory Ore(long now);
    IReadOnlyList<AgencySystemCount> OreInRange(int systemId, long now);
    IReadOnlyList<AgencySystemCount> Bulwark(long now);
    IReadOnlyList<AgencySystemCount> Signatures(long now);
}
