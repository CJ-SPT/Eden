using Eden.Gameplay.Capsuleers;

namespace Eden.Server.Administration;

public sealed partial class SettingsForm
{
    internal CapsuleerPatrolPolicy Patrol { get; set; } = new();

    public int BotPatrolSoloPatrolSeconds
    {
        get => Patrol.SoloPatrolSeconds;
        set => Patrol = Patrol with { SoloPatrolSeconds = value };
    }

    public int BotPatrolSoloMaximumGrids
    {
        get => Patrol.SoloMaximumGrids;
        set => Patrol = Patrol with { SoloMaximumGrids = value };
    }

    public int BotPatrolSoloPursuitMeters
    {
        get => Patrol.SoloPursuitMeters;
        set => Patrol = Patrol with { SoloPursuitMeters = value };
    }

    public int BotPatrolSoloSearchConeDegrees
    {
        get => Patrol.SoloSearchConeDegrees;
        set => Patrol = Patrol with { SoloSearchConeDegrees = value };
    }

    public int BotPatrolSoloGridDwellMinimumSeconds
    {
        get => Patrol.SoloGridDwellMinimumSeconds;
        set => Patrol = Patrol with { SoloGridDwellMinimumSeconds = value };
    }

    public int BotPatrolSoloGridDwellMaximumSeconds
    {
        get => Patrol.SoloGridDwellMaximumSeconds;
        set => Patrol = Patrol with { SoloGridDwellMaximumSeconds = value };
    }

    public int BotPatrolSoloLookIntervalPercent
    {
        get => Patrol.SoloLookIntervalPercent;
        set => Patrol = Patrol with { SoloLookIntervalPercent = value };
    }

    public int BotPatrolExpeditionRattingPercent
    {
        get => Patrol.ExpeditionRattingPercent;
        set => Patrol = Patrol with { ExpeditionRattingPercent = value };
    }

    public int BotPatrolExpeditionRoamingPercent
    {
        get => Patrol.ExpeditionRoamingPercent;
        set => Patrol = Patrol with { ExpeditionRoamingPercent = value };
    }

    public int BotPatrolExpeditionMaximumJumps
    {
        get => Patrol.ExpeditionMaximumJumps;
        set => Patrol = Patrol with { ExpeditionMaximumJumps = value };
    }

    public int BotPatrolExpeditionAdditionalHuntSystems
    {
        get => Patrol.ExpeditionAdditionalHuntSystems;
        set => Patrol = Patrol with { ExpeditionAdditionalHuntSystems = value };
    }

    public int BotPatrolExpeditionHuntSeconds
    {
        get => Patrol.ExpeditionHuntSeconds;
        set => Patrol = Patrol with { ExpeditionHuntSeconds = value };
    }

    public int BotPatrolCampClosedSeconds
    {
        get => Patrol.CampClosedSeconds;
        set => Patrol = Patrol with { CampClosedSeconds = value };
    }

    public decimal BotPatrolCampWithdrawThreatRatio
    {
        get => Patrol.CampWithdrawThreatRatio;
        set => Patrol = Patrol with { CampWithdrawThreatRatio = value };
    }

    public int BotPatrolMilitiaPilotsPerFactionPerFrontline
    {
        get => Patrol.MilitiaPilotsPerFactionPerFrontline;
        set => Patrol = Patrol with { MilitiaPilotsPerFactionPerFrontline = value };
    }

    public int BotPatrolMilitiaRecruitmentJumps
    {
        get => Patrol.MilitiaRecruitmentJumps;
        set => Patrol = Patrol with { MilitiaRecruitmentJumps = value };
    }

    public int BotPatrolMilitiaSortieJumps
    {
        get => Patrol.MilitiaSortieJumps;
        set => Patrol = Patrol with { MilitiaSortieJumps = value };
    }

    public int BotPatrolMilitiaReviewSeconds
    {
        get => Patrol.MilitiaReviewSeconds;
        set => Patrol = Patrol with { MilitiaReviewSeconds = value };
    }

    public int BotPatrolMilitiaPatrolSeconds
    {
        get => Patrol.MilitiaPatrolSeconds;
        set => Patrol = Patrol with { MilitiaPatrolSeconds = value };
    }

    internal CapsuleerCombatRoutinePolicy CombatRoutine { get; set; } = new();

    public int? BotCombatGangFormationPercent
    {
        get => CombatRoutine.GangFormationPercent;
        set => CombatRoutine = CombatRoutine with { GangFormationPercent = value };
    }

    public int BotCombatGangRallyMaximumJumps
    {
        get => CombatRoutine.GangRallyMaximumJumps;
        set => CombatRoutine = CombatRoutine with { GangRallyMaximumJumps = value };
    }

    public int BotCombatGangRallySeconds
    {
        get => CombatRoutine.GangRallySeconds;
        set => CombatRoutine = CombatRoutine with { GangRallySeconds = value };
    }

    public int BotCombatGangFormationSeconds
    {
        get => CombatRoutine.GangFormationSeconds;
        set => CombatRoutine = CombatRoutine with { GangFormationSeconds = value };
    }

    public int BotCombatGangSortieMaximumJumps
    {
        get => CombatRoutine.GangSortieMaximumJumps;
        set => CombatRoutine = CombatRoutine with { GangSortieMaximumJumps = value };
    }

    public int BotCombatGangSortieSeconds
    {
        get => CombatRoutine.GangSortieSeconds;
        set => CombatRoutine = CombatRoutine with { GangSortieSeconds = value };
    }

    public int BotCombatGangRecoverySeconds
    {
        get => CombatRoutine.GangRecoverySeconds;
        set => CombatRoutine = CombatRoutine with { GangRecoverySeconds = value };
    }

    public int BotCombatScoutLeadSeconds
    {
        get => CombatRoutine.ScoutLeadSeconds;
        set => CombatRoutine = CombatRoutine with { ScoutLeadSeconds = value };
    }

    public int BotCombatEngagementThreatPercent
    {
        get => CombatRoutine.EngagementThreatPercent;
        set => CombatRoutine = CombatRoutine with { EngagementThreatPercent = value };
    }

    public int BotCombatGangWithdrawalThreatPercent
    {
        get => CombatRoutine.GangWithdrawalThreatPercent;
        set => CombatRoutine = CombatRoutine with { GangWithdrawalThreatPercent = value };
    }

    public int BotCombatPursuitSeconds
    {
        get => CombatRoutine.PursuitSeconds;
        set => CombatRoutine = CombatRoutine with { PursuitSeconds = value };
    }

    public int BotCombatRetreatHealthPercent
    {
        get => CombatRoutine.RetreatHealthPercent;
        set => CombatRoutine = CombatRoutine with { RetreatHealthPercent = value };
    }

    public int BotCombatRetreatStructurePercent
    {
        get => CombatRoutine.RetreatStructurePercent;
        set => CombatRoutine = CombatRoutine with { RetreatStructurePercent = value };
    }

    public int BotCombatRepairBelowPercent
    {
        get => CombatRoutine.RepairBelowPercent;
        set => CombatRoutine = CombatRoutine with { RepairBelowPercent = value };
    }

    public int BotCombatCapacitorBoosterBelowPercent
    {
        get => CombatRoutine.CapacitorBoosterBelowPercent;
        set => CombatRoutine = CombatRoutine with { CapacitorBoosterBelowPercent = value };
    }

    public int BotCombatOffensiveCapacitorReservePercent
    {
        get => CombatRoutine.OffensiveCapacitorReservePercent;
        set => CombatRoutine = CombatRoutine with { OffensiveCapacitorReservePercent = value };
    }

    public int BotCombatPropulsionCapacitorReservePercent
    {
        get => CombatRoutine.PropulsionCapacitorReservePercent;
        set => CombatRoutine = CombatRoutine with { PropulsionCapacitorReservePercent = value };
    }

    public int BotCombatEmergencyCapacitorPercent
    {
        get => CombatRoutine.EmergencyCapacitorPercent;
        set => CombatRoutine = CombatRoutine with { EmergencyCapacitorPercent = value };
    }

    public int BotCombatEmergencyDefenseBelowPercent
    {
        get => CombatRoutine.EmergencyDefenseBelowPercent;
        set => CombatRoutine = CombatRoutine with { EmergencyDefenseBelowPercent = value };
    }

    public int BotCombatSpareMagazines
    {
        get => CombatRoutine.SpareMagazines;
        set => CombatRoutine = CombatRoutine with { SpareMagazines = value };
    }

    internal CapsuleerRegionalPolicy RegionalRoutine { get; set; } = new();

    public bool BotRegionalRaids
    {
        get => RegionalRoutine.Raids;
        set => RegionalRoutine = RegionalRoutine with { Raids = value };
    }

    public bool BotRegionalInterceptions
    {
        get => RegionalRoutine.Interceptions;
        set => RegionalRoutine = RegionalRoutine with { Interceptions = value };
    }

    public bool BotRegionalEscorts
    {
        get => RegionalRoutine.Escorts;
        set => RegionalRoutine = RegionalRoutine with { Escorts = value };
    }

    public bool BotRegionalDefense
    {
        get => RegionalRoutine.Defense;
        set => RegionalRoutine = RegionalRoutine with { Defense = value };
    }

    public bool BotRegionalSovereigntyScreens
    {
        get => RegionalRoutine.SovereigntyScreens;
        set => RegionalRoutine = RegionalRoutine with { SovereigntyScreens = value };
    }

    public int BotRegionalOperationMaximumJumps
    {
        get => RegionalRoutine.OperationMaximumJumps;
        set => RegionalRoutine = RegionalRoutine with { OperationMaximumJumps = value };
    }

    public int BotRegionalDefenseMaximumJumps
    {
        get => RegionalRoutine.DefenseMaximumJumps;
        set => RegionalRoutine = RegionalRoutine with { DefenseMaximumJumps = value };
    }

    public int BotRegionalOperationSeconds
    {
        get => RegionalRoutine.OperationSeconds;
        set => RegionalRoutine = RegionalRoutine with { OperationSeconds = value };
    }

    public int BotRegionalLaunchIntervalSeconds
    {
        get => RegionalRoutine.LaunchIntervalSeconds;
        set => RegionalRoutine = RegionalRoutine with { LaunchIntervalSeconds = value };
    }

    public int BotRegionalLossRecoverySeconds
    {
        get => RegionalRoutine.LossRecoverySeconds;
        set => RegionalRoutine = RegionalRoutine with { LossRecoverySeconds = value };
    }

    public int BotRegionalReportLifetimeSeconds
    {
        get => RegionalRoutine.ReportLifetimeSeconds;
        set => RegionalRoutine = RegionalRoutine with { ReportLifetimeSeconds = value };
    }

    public int BotRegionalReportIntervalSeconds
    {
        get => RegionalRoutine.ReportIntervalSeconds;
        set => RegionalRoutine = RegionalRoutine with { ReportIntervalSeconds = value };
    }

    public int BotRegionalOffensiveShiftHours
    {
        get => RegionalRoutine.OffensiveShiftHours;
        set => RegionalRoutine = RegionalRoutine with { OffensiveShiftHours = value };
    }

    public int BotRegionalAttackPressure
    {
        get => RegionalRoutine.AttackPressure;
        set => RegionalRoutine = RegionalRoutine with { AttackPressure = value };
    }

    public int BotRegionalLossPressure
    {
        get => RegionalRoutine.LossPressure;
        set => RegionalRoutine = RegionalRoutine with { LossPressure = value };
    }

    public int BotRegionalPressureDecayPerMinute
    {
        get => RegionalRoutine.PressureDecayPerMinute;
        set => RegionalRoutine = RegionalRoutine with { PressureDecayPerMinute = value };
    }

    public int BotRegionalOffensivePressureLimit
    {
        get => RegionalRoutine.OffensivePressureLimit;
        set => RegionalRoutine = RegionalRoutine with { OffensivePressureLimit = value };
    }
}
