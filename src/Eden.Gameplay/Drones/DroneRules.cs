using Eden.Gameplay.Combat;
using Eden.Gameplay.Content;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;

namespace Eden.Gameplay.Drones;

public sealed record DroneSkillModifier(DroneSkill Skill, DroneSkill RequiredSkill, DogmaAttributeId Attribute, double PerLevel);

public static class DroneRules
{
    public const int CombatDroneGroup = 100;

    public const double LightBandwidth = 5;
    public const double MediumBandwidth = 10;
    public const double BaseControlRange = 20_000;
    public const double BaseMiningAmountPercent = 100;

    // EVE University, Drones: deployed drones lose their controller beyond 500 km.
    public const double ShutdownDistance = 500_000;
    public const double RecallRange = 2500;
    public const double LaunchOffset = 100;

    // Pinned client skill attributes: 292 (damage), 294 (optimal), 459 (control
    // range), 2603 (navigation), and 327/335/337 (hull/armor/shield durability).
    private const double OperationDamagePerLevel = .05;
    private const double InterfacingDamagePerLevel = .1;
    private const double SpecializationDamagePerLevel = .02;
    private const double NavigationSpeedPerLevel = .05;
    private const double DurabilityPerLevel = .05;
    private const double SharpshootingOptimalPerLevel = .05;
    private const double AvionicsRangePerLevel = 5000;
    private const double AdvancedAvionicsRangePerLevel = 3000;

    private static readonly DroneSkill[] s_specializations =
    [
        DroneSkill.AmarrDroneSpecialization,
        DroneSkill.MinmatarDroneSpecialization,
        DroneSkill.GallenteDroneSpecialization,
        DroneSkill.CaldariDroneSpecialization,
        DroneSkill.MutatedDroneSpecialization,
    ];

    // The local fitting graph applies these owner-required-skill modifiers to the
    // drone types in its bay. Effect 1730 uses the source skill as its selector.
    public static IReadOnlyList<DroneSkillModifier> CombatSkillModifiers { get; } =
    [
        new(DroneSkill.DroneInterfacing, DroneSkill.Drones, DogmaAttributeId.DamageMultiplier, InterfacingDamagePerLevel),
        new(DroneSkill.DroneNavigation, DroneSkill.Drones, DogmaAttributeId.MaxVelocity, NavigationSpeedPerLevel),
        new(DroneSkill.DroneSharpshooting, DroneSkill.Drones, DogmaAttributeId.MaxRange, SharpshootingOptimalPerLevel),
        new(DroneSkill.DroneDurability, DroneSkill.Drones, DogmaAttributeId.ShieldCapacity, DurabilityPerLevel),
        new(DroneSkill.DroneDurability, DroneSkill.Drones, DogmaAttributeId.ArmorHitPoints, DurabilityPerLevel),
        new(DroneSkill.DroneDurability, DroneSkill.Drones, DogmaAttributeId.StructureHitPoints, DurabilityPerLevel),
        DamageSkill(DroneSkill.LightDroneOperation, OperationDamagePerLevel),
        DamageSkill(DroneSkill.MediumDroneOperation, OperationDamagePerLevel),
        DamageSkill(DroneSkill.HeavyDroneOperation, OperationDamagePerLevel),
        DamageSkill(DroneSkill.SentryDroneInterfacing, OperationDamagePerLevel),
        .. s_specializations.Select(skill => DamageSkill(skill, SpecializationDamagePerLevel)),
    ];

    private static DroneSkillModifier DamageSkill(DroneSkill skill, double perLevel) =>
        new(skill, skill, DogmaAttributeId.DamageMultiplier, perLevel);

    // Initial Eden policy; Tranquility's private NPC target-selection AI is not available.
    public const double NpcRetaliationChance = .25;

    public static bool SupportsHull(int typeId) =>
        BuildContentPolicy.Current.DroneHullTypes.Contains(typeId)
        || Eden.Gameplay.Ships.HullSupportRules.IsTechTwoSubcapital(typeId)
        || Eden.Gameplay.Ships.HullSupportRules.IsStrategicCruiser(typeId)
        || Eden.Gameplay.Ships.HullSupportRules.IsCarrier(typeId)
        || Eden.Gameplay.Ships.HullSupportRules.IsForceAuxiliary(typeId);

    public static bool SupportsOwnerSkill(int skill) =>
        (DroneSkill)skill
            is DroneSkill.Drones
                or DroneSkill.LightDroneOperation
                or DroneSkill.MediumDroneOperation
                or DroneSkill.HeavyDroneOperation
                or DroneSkill.SentryDroneInterfacing
                or DroneSkill.MiningDroneOperation
                or DroneSkill.MiningDroneSpecialization
                or DroneSkill.IceHarvestingDroneOperation
                or DroneSkill.IceHarvestingDroneSpecialization
                or DroneSkill.RepairDroneOperation
                or DroneSkill.SalvageDroneOperation
                or DroneSkill.SalvageDroneSpecialization;

    public static CombatDroneKind Kind(double bandwidth, IReadOnlySet<int> requiredSkills)
    {
        if (!double.IsFinite(bandwidth) || bandwidth <= 0)
        {
            throw new InvalidDataException("Invalid combat drone bandwidth.");
        }
        if (requiredSkills.Contains((int)DroneSkill.SentryDroneInterfacing))
        {
            return CombatDroneKind.Sentry;
        }
        if (requiredSkills.Contains((int)DroneSkill.HeavyDroneOperation))
        {
            return CombatDroneKind.Heavy;
        }
        if (requiredSkills.Contains((int)DroneSkill.MediumDroneOperation))
        {
            return CombatDroneKind.Medium;
        }
        if (requiredSkills.Contains((int)DroneSkill.LightDroneOperation) || bandwidth == LightBandwidth)
        {
            return CombatDroneKind.Light;
        }
        // Preserve typed calculation callers that predate explicit kind metadata.
        return bandwidth == MediumBandwidth
            ? CombatDroneKind.Medium
            : throw new InvalidDataException("The combat drone operation kind is unknown.");
    }

    public static double OwnerAccuracyRoll(double roll) => (roll - NpcRetaliationChance) / (1 - NpcRetaliationChance);

    public static DroneRetaliation Retaliation(
        DroneContact drone,
        SpacePosition source,
        SpacePosition velocity,
        double signature,
        DroneNpcWeapon weapon,
        double roll
    ) => Retaliation(drone, source, velocity, signature, weapon, roll, 0, 0);

    public static DroneRetaliation Retaliation(
        DroneContact drone,
        SpacePosition source,
        SpacePosition velocity,
        double signature,
        DroneNpcWeapon weapon,
        double roll,
        double sourceRadius,
        long now
    )
    {
        double quality = weapon.ChainLightning is { } warhead
            ? MissileRules.Application(warhead, signature, drone.Velocity.Length)
            : CombatDamage.ShotQuality(
                CombatDamage.HitChance(
                    Math.Max(0, drone.Position.DistanceTo(source) - drone.Profile.Radius - sourceRadius),
                    CombatDamage.AngularVelocity(drone.Position - source, drone.Velocity - velocity),
                    signature,
                    weapon.Optimal,
                    weapon.Falloff,
                    weapon.Tracking,
                    weapon.SignatureReference
                ),
                roll / NpcRetaliationChance
            );
        return new(CombatDamage.Apply(drone.Health.Remaining, drone.Profile.Defense, weapon.Damage.Scale(quality), drone.Id, now), quality);
    }

    public static double ControlRange(IReadOnlyDictionary<DroneSkill, int> skills) =>
        BaseControlRange
        + AvionicsRangePerLevel * skills.GetValueOrDefault(DroneSkill.DroneAvionics)
        + AdvancedAvionicsRangePerLevel * skills.GetValueOrDefault(DroneSkill.AdvancedDroneAvionics);

    public static int LaunchableCount(int requested, double unitBandwidth, int remainingSlots, double remainingBandwidth)
    {
        if (remainingSlots <= 0 || remainingBandwidth <= 0 || !double.IsFinite(remainingBandwidth))
        {
            return 0;
        }
        return (int)Math.Min(Math.Min(requested, remainingSlots), Math.Floor(remainingBandwidth / unitBandwidth));
    }

    public static void CheckLaunch(
        int active,
        double usedBandwidth,
        int count,
        double bandwidth,
        int maximumCount,
        double availableBandwidth
    )
    {
        if (count <= 0 || active + count > maximumCount)
        {
            throw new InvalidDataException("The trained skills and effective drone control limit do not allow this launch.");
        }
        if (!double.IsFinite(availableBandwidth) || usedBandwidth + bandwidth > availableBandwidth)
        {
            throw new InvalidDataException("The ship does not have enough drone bandwidth.");
        }
    }

    public static DroneProfile ApplySkills(
        DroneProfile profile,
        IReadOnlyDictionary<DroneSkill, int> skills,
        IReadOnlySet<int> requiredSkills
    )
    {
        if (profile.FighterGroup != 0)
        {
            return profile;
        }
        if (profile.Utility is not null)
        {
            profile = UtilityDroneRules.ApplySkills(profile, skills, requiredSkills);
        }
        var kind = profile.Kind == CombatDroneKind.Unspecified ? Kind(profile.Bandwidth, requiredSkills) : profile.Kind;
        var operationSkill = kind switch
        {
            CombatDroneKind.Light => DroneSkill.LightDroneOperation,
            CombatDroneKind.Medium => DroneSkill.MediumDroneOperation,
            CombatDroneKind.Heavy => DroneSkill.HeavyDroneOperation,
            CombatDroneKind.Sentry => DroneSkill.SentryDroneInterfacing,
            CombatDroneKind.Utility => DroneSkill.Drones,
            _ => throw new InvalidDataException("Unsupported combat drone operation kind."),
        };
        int operation = kind == CombatDroneKind.Utility ? 0 : skills.GetValueOrDefault(operationSkill);
        double damage =
            (1 + operation * OperationDamagePerLevel)
            * (1 + skills.GetValueOrDefault(DroneSkill.DroneInterfacing) * InterfacingDamagePerLevel);
        foreach (var skill in s_specializations)
        {
            if (requiredSkills.Contains((int)skill))
            {
                damage *= 1 + skills.GetValueOrDefault(skill) * SpecializationDamagePerLevel;
            }
        }
        double durability = 1 + skills.GetValueOrDefault(DroneSkill.DroneDurability) * DurabilityPerLevel;
        return profile with
        {
            Kind = kind,
            Damage = profile.Damage.Scale(damage),
            MaximumSpeed =
                profile.MaximumSpeed * (float)(1 + skills.GetValueOrDefault(DroneSkill.DroneNavigation) * NavigationSpeedPerLevel),
            Optimal = profile.Optimal * (1 + skills.GetValueOrDefault(DroneSkill.DroneSharpshooting) * SharpshootingOptimalPerLevel),
            Defense = profile.Defense with
            {
                Shield = profile.Defense.Shield * durability,
                Armor = profile.Defense.Armor * durability,
                Structure = profile.Defense.Structure * durability,
            },
        };
    }

    public static DroneContact Move(
        DroneContact drone,
        SpacePosition target,
        float targetRadius,
        bool orbit,
        int stamp,
        double seconds,
        double? commandRange = null
    )
    {
        drone = Eden.Gameplay.Exploration.AbyssalDroneEnvironment.Refresh(drone);
        var profile = drone.Profile;
        if (profile.Kind == CombatDroneKind.Sentry)
        {
            return drone with { Velocity = SpacePosition.Zero, SpeedLimit = 0, Orbiting = false };
        }
        double range = commandRange ?? (orbit ? profile.OrbitRange : 0);
        double centerRange = range + targetRadius + profile.Radius;
        double distance = drone.Position.DistanceTo(target);
        bool orbiting = orbit && distance <= centerRange + profile.Optimal;
        float speed = orbiting ? profile.OrbitSpeed : profile.MaximumSpeed;
        if (commandRange is not null && !orbit && distance <= centerRange)
        {
            return drone with { Velocity = SpacePosition.Zero, SpeedLimit = speed, Orbiting = false };
        }
        var direction = orbiting
            ? OrbitCourse.Direction(drone.Id, stamp, drone.Position, target, centerRange)
            : (target - drone.Position).Unit;
        // Free-ball inertial integration uses Carbon's mass/agility time constant.
        double inertia = profile.Mass * profile.Agility / NpcEncounterDefinitions.InertiaMassScale;
        double decay = Math.Exp(-seconds / inertia);
        var desired = direction * speed;
        var velocity = desired + (drone.Velocity - desired) * decay;
        var position = drone.Position + desired * seconds + (drone.Velocity - desired) * (inertia * (1 - decay));
        if (commandRange is not null && !orbit && (position - target).Dot(direction) >= -centerRange)
        {
            position = target - direction * centerRange;
            velocity = SpacePosition.Zero;
        }
        return Eden.Gameplay.Exploration.AbyssalDroneEnvironment.Refresh(
            drone with
            {
                Position = position,
                Velocity = velocity,
                SpeedLimit = speed,
                Orbiting = orbiting,
            }
        );
    }

    public static DamageVector Shot(DroneContact drone, SpacePosition target, SpacePosition velocity, double signature, double roll) =>
        Shot(drone, target, velocity, signature, roll, 0);

    public static DamageVector Shot(
        DroneContact drone,
        SpacePosition target,
        SpacePosition velocity,
        double signature,
        double roll,
        double targetRadius
    )
    {
        var profile = drone.Profile;
        if (profile.FighterAttack is { } missile)
        {
            double range = Math.Max(0, drone.Position.DistanceTo(target) - profile.Radius - targetRadius);
            double attenuation = 1;
            if (range > profile.Optimal)
            {
                double falloff = profile.Falloff > 0 ? (range - profile.Optimal) / profile.Falloff : double.PositiveInfinity;
                attenuation = Math.Pow(0.5, falloff * falloff);
            }
            double application = MissileRules.Application(missile, Math.Max(1, signature), velocity.Length);
            return missile.Damage.Scale(drone.SquadronSize * application * attenuation);
        }
        double chance = CombatDamage.HitChance(
            Math.Max(0, drone.Position.DistanceTo(target) - profile.Radius - targetRadius),
            CombatDamage.AngularVelocity(target - drone.Position, velocity - drone.Velocity),
            signature,
            profile.Optimal,
            profile.Falloff,
            profile.Tracking,
            profile.SignatureReference
        );
        return profile.Damage.Scale(CombatDamage.ShotQuality(chance, roll));
    }
}
