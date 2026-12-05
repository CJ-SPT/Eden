using Eden.Gameplay.Ammunition;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Defenses;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Capsuleers;

// Build 3662168 combat hull type IDs for generated interceptor and assault frigate patrols.
public enum GangFrigate
{
    Stiletto = 11198,
    Crow = 11176,
    Wolf = 11371,
    Harpy = 11381,
}

public sealed record CapsuleerAttacker(
    long PilotId,
    long ShipId,
    int TypeId,
    SpacePosition Position,
    SpacePosition Velocity,
    double Radius,
    double Signature,
    long AttackedAt,
    bool Tackling,
    bool Npc
);

public sealed record CapsuleerLock(long TargetId, long ReadyAt);

public sealed record CapsuleerModuleCycle(
    long ModuleId,
    int TypeId,
    DogmaEffect Effect,
    long TargetId,
    long StartedAt,
    long ReadyAt,
    int ChargeTypeId = 0
)
{
    public int FlagId { get; init; }
    public bool Unavailable { get; init; }
    public PropulsionModule? Propulsion { get; init; }
    public TackleModule? Tackle { get; init; }
    public Hardener? Hardener { get; init; }
    public CapacitorCycle? Capacitor { get; init; }
    public ElectronicWarfareContact[] ElectronicWarfare { get; init; } = [];
    public SignatureSuppressor? SignatureSuppression { get; init; }
    public SignatureSuppressionSchedule? SuppressionSchedule { get; init; }
    public AssaultDamageControl? AssaultDamageControl { get; init; }
    public AssaultDamageControlSchedule? ControlSchedule { get; init; }
}

public sealed record CapsuleerDefenseState
{
    public long ShipId { get; init; }
    public long TargetId { get; init; }
    public long LastAttackAt { get; init; }
    public bool Retreating { get; init; }
    public long RecallUntil { get; init; }
    public bool DroneLaunchAttempted { get; init; }
    public int MotionStamp { get; init; } = int.MinValue;
    public CapsuleerLock[] Locks { get; init; } = [];
    public CapsuleerModuleCycle[] Cycles { get; init; } = [];
    public CapsuleerModuleBudget[] Budgets { get; init; } = [];
    public CapsuleerLock? RepairLock { get; init; }
    public RemoteRepairCycle[] RemoteRepairs { get; init; } = [];
}

public static class CapsuleerDefenseRules
{
    public const double OffensiveCapacitorReserve = .2;
    public const double RepairFraction = .8;
    public const double CapacitorBoosterFraction = .3;
    public const double EmergencyFraction = .4;
    public const double RetreatHealthFraction = .35;
    public const double RetreatStructureFraction = .75;
    public static readonly TimeSpan RecallTimeout = TimeSpan.FromSeconds(10);

    public static CapsuleerAttacker? Select(IReadOnlyList<CapsuleerAttacker> attackers) =>
        attackers
            .OrderByDescending(attacker => attacker.Tackling)
            .ThenByDescending(attacker => attacker.AttackedAt)
            .ThenBy(attacker => attacker.ShipId)
            .FirstOrDefault();

    public static ChargeSize? PatrolWeaponSize(HullClass hull) =>
        hull switch
        {
            HullClass.Frigate
            or HullClass.AssaultFrigate
            or HullClass.CovertOps
            or HullClass.Interceptor
            or HullClass.StealthBomber
            or HullClass.ElectronicAttack
            or HullClass.ExpeditionFrigate
            or HullClass.LogisticsFrigate
            or HullClass.PrototypeExploration
            or HullClass.Destroyer
            or HullClass.Interdictor
            or HullClass.CommandDestroyer
            or HullClass.TacticalDestroyer => ChargeSize.Small,
            HullClass.Cruiser
            or HullClass.HeavyAssaultCruiser
            or HullClass.Logistics
            or HullClass.ForceRecon
            or HullClass.CombatReconShip
            or HullClass.HeavyInterdictionCruiser
            or HullClass.StrategicCruiser
            or HullClass.FlagCruiser
            or HullClass.Yacht
            or HullClass.CombatBattlecruiser
            or HullClass.CommandShip
            or HullClass.ExpeditionCommand => ChargeSize.Medium,
            HullClass.AttackBattlecruiser
            or HullClass.Battleship
            or HullClass.EliteBattleship
            or HullClass.BlackOps
            or HullClass.Marauder => ChargeSize.Large,
            _ => null,
        };

    public static bool CombatShip(HullClass hull, int tech, bool hasDamage) => CombatShip(hull, tech, hasDamage, 0);

    public static bool CombatShip(HullClass hull, int tech, bool hasDamage, int typeId) =>
        hasDamage
        && hull != HullClass.Shuttle
        && (
            HullSupportRules.IsClass(hull, HullCohort.Combat, tech)
            || HullSupportRules.IsClass(hull, HullCohort.Small, tech)
            || tech == 2
                && (
                    hull == HullClass.Interdictor
                    || hull == HullClass.Interceptor && (GangFrigate)typeId is GangFrigate.Stiletto or GangFrigate.Crow
                    || hull == HullClass.AssaultFrigate && (GangFrigate)typeId is GangFrigate.Wolf or GangFrigate.Harpy
                )
        );

    public static bool Retreat(ShipHealth health, bool hasDamage, CapsuleerCombatRoutinePolicy? policy = null)
    {
        policy ??= CapsuleerCombatRoutinePolicy.Default;
        double Effective(double shield, double armor, double structure) =>
            shield / Math.Max(.001, health.Defense.ShieldResonance.Total / 4)
            + armor / Math.Max(.001, health.Defense.ArmorResonance.Total / 4)
            + structure / Math.Max(.001, health.Defense.StructureResonance.Total / 4);
        double maximum = Effective(health.Defense.Shield, health.Defense.Armor, health.Defense.Structure);
        double remaining = Effective(health.Remaining.Shield, health.Remaining.Armor, health.Remaining.Structure);
        return !hasDamage
            || maximum <= 0
            || remaining / maximum < policy.RetreatHealthPercent / 100d
            || Fraction(health.Remaining.Structure, health.Defense.Structure) < policy.RetreatStructurePercent / 100d;
    }

    public static double Fraction(double current, double maximum) => maximum > 0 ? Math.Clamp(current / maximum, 0, 1) : 1;

    public static bool Offensive(bool combatShip, bool retreating, bool warpBlocked) => combatShip && !retreating || warpBlocked;

    public static bool ShouldActivate(
        DogmaEffect effect,
        double cost,
        ShipHealth health,
        double capacitor,
        double capacity,
        bool offensive,
        bool locked,
        bool blocked,
        bool shieldTank,
        bool fightingRetreat = false,
        CapsuleerCombatRoutinePolicy? policy = null
    )
    {
        policy ??= CapsuleerCombatRoutinePolicy.Default;
        double fraction = Fraction(capacitor, capacity);
        bool affordable = double.IsFinite(cost) && cost >= 0 && capacitor >= cost;
        bool reserved = affordable && (cost == 0 || Fraction(capacitor - cost, capacity) >= policy.OffensiveCapacitorReservePercent / 100d);
        bool emergency = affordable && fightingRetreat;
        double shield = Fraction(health.Remaining.Shield, health.Defense.Shield);
        double armor = Fraction(health.Remaining.Armor, health.Defense.Armor);
        double hull = Fraction(health.Remaining.Structure, health.Defense.Structure);
        double repairBelow = policy.RepairBelowPercent / 100d;
        return effect switch
        {
            DogmaEffect.CapacitorBoosting => fraction < policy.CapacitorBoosterBelowPercent / 100d,
            DogmaEffect.ShieldBoosting or DogmaEffect.AncillaryShieldBoosting => affordable && shield < repairBelow,
            DogmaEffect.ArmorRepair or DogmaEffect.AncillaryArmorRepair => affordable && armor < repairBelow,
            DogmaEffect.StructureRepair => affordable && hull < repairBelow,
            DogmaEffect.ActiveShieldResistance or DogmaEffect.ActiveArmorResistance => affordable,
            DogmaEffect.AssaultDamageControl or DogmaEffect.SignatureSuppression => affordable
                && (shieldTank ? shield : armor) < policy.EmergencyDefenseBelowPercent / 100d,
            DogmaEffect.WarpCoreStabilizer => affordable && blocked,
            DogmaEffect.Afterburner or DogmaEffect.Microwarpdrive => affordable,
            DogmaEffect.SensorBooster
            or DogmaEffect.TrackingComputer
            or DogmaEffect.MissileGuidanceComputer
            or DogmaEffect.OmnidirectionalTrackingLink => reserved && offensive,
            DogmaEffect.LaserFired or DogmaEffect.ProjectileFired or DogmaEffect.UseMissiles or DogmaEffect.AutoTargetingMissile => (
                reserved || emergency
            )
                && offensive
                && locked,
            DogmaEffect.StasisWebifier or DogmaEffect.WarpDisruptor or DogmaEffect.WarpScrambler or DogmaEffect.EnergyNosferatu =>
                affordable && offensive && locked,
            DogmaEffect.PlayerEcm
            or DogmaEffect.SensorDampener
            or DogmaEffect.TrackingDisruptor
            or DogmaEffect.GuidanceDisruptor
            or DogmaEffect.TargetPainter
            or DogmaEffect.EnergyNeutralizer => (reserved || emergency) && offensive && locked,
            _ => false,
        };
    }

    public static long NextDeadline(CapsuleerDefenseState? state, long now, long elapsed, long ordinary)
    {
        if (state is null)
        {
            return ordinary;
        }
        long next = state
            .Cycles.Select(cycle => cycle.ReadyAt)
            .Concat(state.Locks.Select(scan => scan.ReadyAt))
            .Where(deadline => deadline > now)
            .DefaultIfEmpty(long.MaxValue)
            .Min();
        return next == long.MaxValue ? ordinary : Math.Min(ordinary, checked(elapsed + next - now));
    }
}
