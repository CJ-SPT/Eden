namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerCombatRoutinePolicy
{
    public static CapsuleerCombatRoutinePolicy Default { get; } = new();

    public int? GangFormationPercent { get; init; }
    public int GangRallyMaximumJumps { get; init; } = RoamingGangRules.MaximumRallyJumps;
    public int GangRallySeconds { get; init; } = 240;
    public int GangFormationSeconds { get; init; } = 30;
    public int GangSortieMaximumJumps { get; init; } = RoamingGangRules.MaximumJumps;
    public int GangSortieSeconds { get; init; } = 600;
    public int GangRecoverySeconds { get; init; } = 120;
    public int ScoutLeadSeconds { get; init; } = 8;
    public int EngagementThreatPercent { get; init; } = 150;
    public int GangWithdrawalThreatPercent { get; init; } = 200;
    public int PursuitSeconds { get; init; } = (int)PvpTactics.PursuitSeconds;
    public int RetreatHealthPercent { get; init; } = 35;
    public int RetreatStructurePercent { get; init; } = 75;
    public int RepairBelowPercent { get; init; } = 80;
    public int CapacitorBoosterBelowPercent { get; init; } = 30;
    public int OffensiveCapacitorReservePercent { get; init; } = 20;
    public int PropulsionCapacitorReservePercent { get; init; } = 25;
    public int EmergencyCapacitorPercent { get; init; } = 10;
    public int EmergencyDefenseBelowPercent { get; init; } = 40;
    public int SpareMagazines { get; init; } = 5;

    public int FormationChance(int roamPercent) => GangFormationPercent ?? roamPercent;

    public bool AllowsRoaming(int roamPercent, bool roamingGangs) => roamPercent > 0 || roamingGangs && FormationChance(roamPercent) > 0;

    public void Validate()
    {
        if (GangFormationPercent is < 0 or > 100 || GangRallyMaximumJumps is < 0 or > 8 || GangSortieMaximumJumps is < 1 or > 8)
        {
            throw new InvalidDataException(
                "Gang formation chance must be 0 to 100 percent, rally range 0 to 8 jumps and sortie range 1 to 8."
            );
        }
        if (
            GangRallySeconds is < 30 or > 3_600
            || GangFormationSeconds is < 5 or > 300
            || GangSortieSeconds is < 60 or > 3_600
            || GangRecoverySeconds is < 1 or > 3_600
            || ScoutLeadSeconds is < 0 or > 60
        )
        {
            throw new InvalidDataException("Gang rally, formation, sortie, recovery or scout lead falls outside the supported time range.");
        }
        if (EngagementThreatPercent is < 25 or > 500 || GangWithdrawalThreatPercent is < 50 or > 1_000 || PursuitSeconds is < 1 or > 120)
        {
            throw new InvalidDataException("Combat threat ratios or the pursuit prediction horizon fall outside the supported range.");
        }
        if (
            RetreatHealthPercent is < 0 or > 100
            || RetreatStructurePercent is < 0 or > 100
            || RepairBelowPercent is < 0 or > 100
            || CapacitorBoosterBelowPercent is < 0 or > 100
            || OffensiveCapacitorReservePercent is < 0 or > 100
            || PropulsionCapacitorReservePercent is < 0 or > 100
            || EmergencyCapacitorPercent is < 0 or > 100
            || EmergencyDefenseBelowPercent is < 0 or > 100
            || SpareMagazines is < 0 or > 20
        )
        {
            throw new InvalidDataException("Combat resource thresholds must be 0 to 100 percent and spare magazines must be 0 to 20.");
        }
    }
}
