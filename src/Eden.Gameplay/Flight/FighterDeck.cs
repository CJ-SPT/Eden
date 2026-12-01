using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;

namespace Eden.Gameplay.Flight;

public enum FighterClass
{
    Light,
    Support,
    Heavy,
}

public enum FighterMovementKind
{
    Stop,
    Orbit,
    Follow,
    GoToPoint,
}

public sealed record FighterMovementPoint(double X, double Y, double Z)
{
    public SpacePosition Position() => new(X, Y, Z);
}

public sealed record FighterMovement(FighterMovementKind Kind, long TargetId = 0, double Range = 0, FighterMovementPoint? Point = null);

public sealed record FighterRefuelCycle(long StartedAt, long EndsAt);

public sealed record FighterTube(int Flag, long SquadronId, int TypeId, int Count)
{
    public FighterRefuelCycle? Refuelling { get; init; }
}

public sealed record FighterInSpace(int Flag, long SquadronId, int TypeId, int Count, DroneActivity Activity)
{
    public long? RecallWarpEndsAt { get; init; }
    public FighterMobilityCycle? Mobility { get; init; }
    public bool MobilityActive { get; init; }
    public FighterSalvoCycle? Salvo { get; init; }
    public bool SalvoActive { get; init; }
    public FighterTackleCycle? Tackle { get; init; }
    public FighterSacrificeCycle? Sacrifice { get; init; }
}

public sealed record FighterDeckSnapshot(IReadOnlyList<FighterTube> Tubes, IReadOnlyList<FighterInSpace> Squadrons);

public sealed record FighterLaunch(FighterInSpace Squadron, InventoryChange Inventory);

public sealed record FighterTubeChange(int Flag, FighterTube? Tube, IReadOnlyList<InventoryChange> Inventory);

public interface IPilotFighterDeck
{
    FighterDeckSnapshot Read(long pilotId, long shipId);
    IReadOnlyList<FighterLaunch> Launch(long pilotId, long shipId, IReadOnlyList<int> flags, long now);
    FighterTubeChange Load(long pilotId, long shipId, long stackId, int flag);
    FighterTubeChange Unload(long pilotId, long shipId, int flag);
    void Move(long pilotId, long hostId, IReadOnlyList<long> squadrons, FighterMovement movement, long now, StructureControlToken? token);
    bool Abandon(long pilotId, long hostId, long squadron, long now, StructureControlToken? token);
    InventoryChange? Recover(long pilotId, long shipId, long squadron, InventoryFlag hold, long now);
    void SetMobility(long pilotId, long shipId, IReadOnlyList<long> squadrons, bool activate, long now, SpacePosition? destination = null);
}

public interface IPilotFighterOrders
{
    void OrderFighters(long pilotId, IReadOnlyList<long> squadrons, DroneOrder order, long? target, IReadOnlySet<long> locks, long now);
    void SetSecondaryAbility(
        long pilotId,
        long shipId,
        IReadOnlyList<long> squadrons,
        long? target,
        bool locked,
        long now,
        SpacePosition? point = null
    );
}

public sealed record StandupFighterBay(double Capacity, double Used);

public interface IStandupFighterInventory
{
    StandupFighterBay Bay(long pilotId, long structureId);
    IReadOnlyList<InventoryChange> MoveStandupFighters(long pilotId, long structureId, long itemId, int? quantity, bool deposit);
}

public interface IStandupFighterFlight
{
    void Assign(long pilotId, long structureId);
    void Release(long pilotId, long structureId, long now);
    void Recall(long pilotId, long structureId, IReadOnlyList<long> squadrons, long now);
    void SetMobility(
        StructureControlToken token,
        IReadOnlyList<long> squadrons,
        bool activate,
        long now,
        SpacePosition? destination = null
    );
    void AdvanceReturns(long now);
}

public interface IStandupFighterCombat
{
    IReadOnlyList<FighterPrimaryActivation> OrderAttack(
        StructureControlToken token,
        IReadOnlyList<long> squadrons,
        long? targetId,
        long now
    );
    void SetSecondaryAbility(
        StructureControlToken token,
        IReadOnlyList<long> squadrons,
        long? targetId,
        long now,
        SpacePosition? point = null
    );
    void AdvanceCombat(long now);
    IReadOnlyList<DroneHit> TakeHits(StructureControlToken token);
}

public sealed record FighterPrimaryActivation(long SquadronId, int DurationMilliseconds);

public static class FighterDeckRules
{
    // Build 3662168 inventory flags, from the client inventory constants.
    public const int FirstTube = 159;
    public const int MaximumTubes = 5;
    public const int SecondarySlot = 2;
    public const double DefaultOrbitRange = 1_500;

    // EVE.js fighterRuntime.js uses 5 km between the surfaces for recovery.
    public const double RecoveryRange = 5_000;
    public const int Caiman = 45647;
    public const int Komodo = 45649;

    public static bool IsTube(int flag) => flag is >= FirstTube and < FirstTube + MaximumTubes;

    public static bool Supports(int group, int typeId) =>
        CapitalTravelRules.CarrierConduitHull(group)
        || (group, typeId) is ((int)HullClass.Dreadnought, Caiman) or ((int)HullClass.Titan, Komodo);

    public static bool FighterHullModifier(int skill, DogmaAttributeId attribute, DogmaOperation operation) =>
        (skill, operation) switch
        {
            ((int)HullBonusSkill.Fighters, DogmaOperation.PostPercent) => IsDamageBonus(attribute)
                || attribute
                    is DogmaAttributeId.MaxVelocity
                        or DogmaAttributeId.ShieldCapacity
                        or DogmaAttributeId.FighterAttackMissileExplosionRadius
                        or DogmaAttributeId.FighterAttackMissileExplosionVelocity
                        or DogmaAttributeId.FighterMissilesExplosionRadius
                        or DogmaAttributeId.FighterMissilesExplosionVelocity,
            ((int)HullBonusSkill.SupportFighters, DogmaOperation.PostPercent) => attribute
                is DogmaAttributeId.ShieldCapacity
                    or DogmaAttributeId.MaxVelocity
                    or DogmaAttributeId.FighterNeutralizeAmount
                    or DogmaAttributeId.FighterNeutralizeOptimal
                    or DogmaAttributeId.FighterWebStrength
                    or DogmaAttributeId.FighterWebRange
                    or DogmaAttributeId.FighterDisruptRange
                    or DogmaAttributeId.FighterAfterburnerSpeed
                    or DogmaAttributeId.FighterEcmOptimal
                    or DogmaAttributeId.FighterSquadronOrbitRange
                    or DogmaAttributeId.FighterEcmRadar
                    or DogmaAttributeId.FighterEcmLadar
                    or DogmaAttributeId.FighterEcmGravimetric
                    or DogmaAttributeId.FighterEcmMagnetometric,
            ((int)HullBonusSkill.Fighters, DogmaOperation.PostMultiply) => attribute == DogmaAttributeId.MaxVelocity,
            ((int)HullBonusSkill.LightFighters, DogmaOperation.PostMultiply) => IsDamageBonus(attribute),
            _ => false,
        };

    private static bool IsDamageBonus(DogmaAttributeId attribute) =>
        attribute
            is DogmaAttributeId.FighterAttackMissileDamageMultiplier
                or DogmaAttributeId.FighterTurretDamageMultiplier
                or DogmaAttributeId.FighterMissilesDamageMultiplier;

    public static FighterClass? Class(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        attributes.GetValueOrDefault(DogmaAttributeId.LightFighterSquadron) == 1 ? FighterClass.Light
        : attributes.GetValueOrDefault(DogmaAttributeId.SupportFighterSquadron) == 1 ? FighterClass.Support
        : attributes.GetValueOrDefault(DogmaAttributeId.HeavyFighterSquadron) == 1 ? FighterClass.Heavy
        : null;

    public static FighterClass? StandupClass(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        attributes.GetValueOrDefault(DogmaAttributeId.StandupLightFighterSquadron) == 1 ? FighterClass.Light
        : attributes.GetValueOrDefault(DogmaAttributeId.StandupSupportFighterSquadron) == 1 ? FighterClass.Support
        : attributes.GetValueOrDefault(DogmaAttributeId.StandupHeavyFighterSquadron) == 1 ? FighterClass.Heavy
        : null;

    public static int StandupBays(FighterClass kind, IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        checked(
            (int)
                attributes.GetValueOrDefault(
                    kind switch
                    {
                        FighterClass.Light => DogmaAttributeId.StandupLightFighterSlots,
                        FighterClass.Support => DogmaAttributeId.StandupSupportFighterSlots,
                        _ => DogmaAttributeId.StandupHeavyFighterSlots,
                    }
                )
        );

    public static int Bays(FighterClass kind, IReadOnlyDictionary<DogmaAttributeId, double> hull) =>
        checked(
            (int)
                hull.GetValueOrDefault(
                    kind switch
                    {
                        FighterClass.Light => DogmaAttributeId.LightFighterSlots,
                        FighterClass.Support => DogmaAttributeId.SupportFighterSlots,
                        _ => DogmaAttributeId.HeavyFighterSlots,
                    }
                )
        );
}
