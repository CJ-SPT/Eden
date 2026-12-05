namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerPatrolPolicy
{
    public static CapsuleerPatrolPolicy Default { get; } = new();

    public int SoloPatrolSeconds { get; init; } = 600;
    public int SoloMaximumGrids { get; init; } = PatrolRules.MaximumGrids;
    public int SoloPursuitMeters { get; init; } = (int)PatrolRules.PursuitMeters;
    public int SoloSearchConeDegrees { get; init; } = 5;
    public int SoloGridDwellMinimumSeconds { get; init; } = 18;
    public int SoloGridDwellMaximumSeconds { get; init; } = 40;
    public int SoloLookIntervalPercent { get; init; } = 100;
    public int ExpeditionRattingPercent { get; init; } = NullsecExpeditionRules.RattingDeparturePercent;
    public int ExpeditionRoamingPercent { get; init; } = -1;
    public int ExpeditionMaximumJumps { get; init; } = NullsecExpeditionRules.MaximumJumps;
    public int ExpeditionAdditionalHuntSystems { get; init; } = NullsecExpeditionRules.MaximumAdditionalHuntSystems;
    public int ExpeditionHuntSeconds { get; init; } = 600;
    public int CampClosedSeconds { get; init; } = -1;
    public decimal CampWithdrawThreatRatio { get; init; } = 2m;
    public int MilitiaPilotsPerFactionPerFrontline { get; init; } = 2;
    public int MilitiaRecruitmentJumps { get; init; } = 6;
    public int MilitiaSortieJumps { get; init; } = 4;
    public int MilitiaReviewSeconds { get; init; } = 180;
    public int MilitiaPatrolSeconds { get; init; } = 1800;

    public int ExpeditionRoamChance(int roamPercent) => ExpeditionRoamingPercent == -1 ? roamPercent : ExpeditionRoamingPercent;

    public void Validate()
    {
        Range(SoloPatrolSeconds, 30, 3600, "Solo patrol duration");
        Range(SoloMaximumGrids, 1, 12, "Solo patrol grid count");
        Range(SoloPursuitMeters, 5000, (int)PatrolRules.PursuitMeters, "Solo patrol pursuit distance in meters");
        Range(SoloSearchConeDegrees, 1, 45, "Solo patrol search cone in degrees");
        Range(SoloGridDwellMinimumSeconds, 1, 300, "Solo patrol minimum grid wait");
        Range(SoloGridDwellMaximumSeconds, SoloGridDwellMinimumSeconds, 300, "Solo patrol maximum grid wait");
        Range(SoloLookIntervalPercent, 25, 400, "Solo patrol scan interval percent");
        Range(ExpeditionRattingPercent, 0, 100, "Expedition ratting chance");
        Range(ExpeditionRoamingPercent, -1, 100, "Expedition roaming chance");
        Range(ExpeditionMaximumJumps, 1, 12, "Expedition route jump count");
        Range(ExpeditionAdditionalHuntSystems, 0, 6, "Expedition additional hunt systems");
        Range(ExpeditionHuntSeconds, 30, 3600, "Expedition hunt duration");
        Range(CampClosedSeconds, -1, 3600, "Closed gate camp interval");
        if (CampWithdrawThreatRatio is < 1m or > 5m)
        {
            throw new InvalidDataException("The camp withdrawal threat ratio must be between 1 and 5.");
        }
        Range(MilitiaPilotsPerFactionPerFrontline, 0, 8, "Militia pilots per faction per frontline");
        Range(MilitiaRecruitmentJumps, 0, 12, "Militia recruitment route jump count");
        Range(MilitiaSortieJumps, 0, 12, "Militia sortie route jump count");
        Range(MilitiaReviewSeconds, 15, 3600, "Militia patrol review interval");
        Range(MilitiaPatrolSeconds, 60, 7200, "Militia patrol duration");
    }

    private static void Range(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new InvalidDataException($"{name} must be between {minimum} and {maximum}.");
        }
    }
}
