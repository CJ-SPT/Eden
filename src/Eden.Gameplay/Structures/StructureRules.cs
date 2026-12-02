using Eden.Gameplay.Configuration;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Ships;

namespace Eden.Gameplay.Structures;

public static class StructureRules
{
    public const int FuelBlockGroup = 1136;
    public const long FirstStructureId = 1_000_000_000_000;
    public const int CategoryId = 65;
    public const int ServiceCategoryId = 66;
    public const int FirstServiceSlot = 164;
    public const int MaximumServiceSlots = 8;
    public const int FuelBayFlag = 172;
    public const int CoreRoomFlag = 180;
    public const int MaximumNameLength = 100;
    public const int MaximumDescriptionLength = 1000;

    // Build 3662168 structures.const.NO_REINFORCEMENT_WEEKDAY: the native hour-only picker sends this sentinel.
    public const int NoReinforcementWeekday = 255;
    public const int DefaultReinforceHour = 18;
    public const double PlacementRange = 800_000;
    public const double Separation = 1_000_000;
    public const double HighSecurityBoundary = 0.45;
    public const long AnchoringDuration = TimeSpan.TicksPerDay;

    // Build 3662168 structures.const starts dockable deployment with a quarter-hour hull repair.
    public const long InitialAnchorRepairDuration = 15 * TimeSpan.TicksPerMinute;
    public const long RepairDuration = 15 * TimeSpan.TicksPerMinute;
    public const long FlexAnchoringDuration = 45 * TimeSpan.TicksPerMinute;
    public const long UnanchoringDuration = 7 * TimeSpan.TicksPerDay;
    public const long MoonDrillUnanchoringDuration = 3 * TimeSpan.TicksPerDay;
    public const long FuelInterval = TimeSpan.TicksPerHour;
    public const long AbandonmentDuration = 7 * TimeSpan.TicksPerDay;
    public const double FuelBayCapacity = 30_000;

    // Build 3662168 structures.deployment and inventorycommon.const.
    private const decimal HostileMediumDeploymentAdm = 4m;
    private const int Astrahus = 35832;
    private const int Raitaru = 35825;
    private const int Athanor = 35835;
    private const int Moon = 8;
    private const int Stargate = 10;
    private const int CargoContainer = 12;
    private const int Biomass = 14;
    private const int Wreck = 186;
    private const int LargeCollidableObject = 226;
    private const int SpawnContainer = 306;
    private const int SecureCargoContainer = 340;
    private const int AuditLogSecureContainer = 448;
    private const int FreightContainer = 649;
    private const int ControlBunker = 925;
    private const int InfrastructureHub = 1012;
    private const int EncounterSurveillanceSystem = 1273;
    private const int JumpGate = 1408;
    private const int NpcEngineeringComplex = 1876;
    private const int MoonMiningBeacon = 1915;
    private const int IndustrialSupportFacility = 1978;
    private const int StationConversionMonument = 1998;
    private const int CynoJammer = 2016;
    private const int CynoBeacon = 2017;

    public static bool BlocksHostileDeployment(int typeId, decimal defenseMultiplier) =>
        defenseMultiplier >= HostileMediumDeploymentAdm && typeId is Astrahus or Raitaru or Athanor;

    public static bool IsDeploymentHold(int flag) =>
        (InventoryFlag)flag is InventoryFlag.Cargo or InventoryFlag.FleetHangar or InventoryFlag.InfrastructureHold;

    public static double DeploymentSeparation(
        int structureGroup,
        int blockerGroup,
        int blockerCategory,
        bool nearMiningBeacon,
        bool warpPoint = false
    )
    {
        if (blockerGroup == Stargate && structureGroup == JumpGate)
        {
            return 100_000_000;
        }
        if (blockerGroup == Moon && !nearMiningBeacon && !warpPoint)
        {
            return 4_000_000;
        }
        double distance = DeploymentDistance(blockerGroup, (InventoryCategory)blockerCategory);
        return blockerCategory == CategoryId
            ? Math.Min(distance, DeploymentDistance(structureGroup, InventoryCategory.Structure))
            : distance;
    }

    private static double DeploymentDistance(int group, InventoryCategory category) =>
        group switch
        {
            MoonMiningBeacon => 0,
            Biomass
            or Wreck
            or CargoContainer
            or SpawnContainer
            or SecureCargoContainer
            or AuditLogSecureContainer
            or FreightContainer
            or IndustrialSupportFacility => 5_000,
            LargeCollidableObject or StationConversionMonument => 100_000,
            EncounterSurveillanceSystem or ControlBunker => Separation,
            NpcEngineeringComplex => 2_000_000,
            JumpGate or CynoJammer => 500_000,
            CynoBeacon => 200_000,
            InfrastructureHub => 10_000_000,
            _ => category switch
            {
                InventoryCategory.Entity
                or InventoryCategory.Ship
                or InventoryCategory.Drone
                or InventoryCategory.Fighter
                or InventoryCategory.Deployable
                or InventoryCategory.Asteroid => 5_000,
                InventoryCategory.Celestial
                or InventoryCategory.Orbitals
                or InventoryCategory.SovereigntyStructure
                or InventoryCategory.Station
                or InventoryCategory.Starbase
                or InventoryCategory.Structure => Separation,
                _ => 0,
            },
        };

    public static StructureUpkeepState Upkeep(long? lowPowerAt, bool fullPower, long now, int typeId = 0, long? abandonAt = null) =>
        fullPower ? StructureUpkeepState.FullPower
        : AbandonmentDeadline(typeId, lowPowerAt, abandonAt) <= now ? StructureUpkeepState.Abandoned
        : StructureUpkeepState.LowPower;

    // Build 3662168 structures.const.TYPES_THAT_NEVER_GO_ABANDONED.
    private const int MoreauFortizar = 47512;
    private const int DraccousFortizar = 47513;
    private const int HorizonFortizar = 47514;
    private const int MarginisFortizar = 47515;
    private const int PrometheusFortizar = 47516;

    public static bool CanAbandon(int typeId) =>
        typeId is not (MoreauFortizar or DraccousFortizar or HorizonFortizar or MarginisFortizar or PrometheusFortizar);

    public static long? AbandonmentDeadline(int typeId, long? lowPowerAt, long? overrideAt) =>
        CanAbandon(typeId) ? overrideAt ?? lowPowerAt + AbandonmentDuration : null;

    // Build 3662168 structures.const.STATE_CANCELS_UNANCHOR, with the FOB state treated as operational.
    public static bool AllowsGmUnanchoring(StructureState state) =>
        state
            is StructureState.OnlineDeprecated
                or StructureState.Onlining
                or StructureState.ShieldVulnerable
                or StructureState.FobInvulnerable;

    public static bool CorporationIsOldEnough(long createdAt, long now, StructurePolicy policy) =>
        policy.MinimumCorporationAgeDays == 0
        || (decimal)now - createdAt >= (decimal)policy.MinimumCorporationAgeDays * TimeSpan.TicksPerDay;

    public static bool ServiceImplemented(StructureService service) =>
        service
            is StructureService.Docking
                or StructureService.Fitting
                or StructureService.Repair
                or StructureService.Insurance
                or StructureService.Reprocessing
                or StructureService.Market
                or StructureService.Industry
                or StructureService.Manufacturing
                or StructureService.BasicManufacturing
                or StructureService.CapitalManufacturing
                or StructureService.SupercapitalManufacturing
                or StructureService.Laboratory
                or StructureService.TimeResearch
                or StructureService.MaterialResearch
                or StructureService.Copying
                or StructureService.Invention
                or StructureService.MoonMining
                or StructureService.AutomaticMoonMining
                or StructureService.JumpClone
                or StructureService.CynoBeacon
                or StructureService.CynoJammer
                or StructureService.JumpBridge
                or StructureService.CompositeReactions
                or StructureService.HybridReactions
                or StructureService.BiochemicalReactions;

    public static int FuelAmount(StructureFamily family, IReadOnlyList<StructureService> services, double roleBonus, int amount)
    {
        bool matching = family switch
        {
            StructureFamily.Citadel => services.Any(s => s is StructureService.Market or StructureService.Medical),
            StructureFamily.EngineeringComplex => services.Any(s =>
                s
                    is StructureService.BasicManufacturing
                        or StructureService.CapitalManufacturing
                        or StructureService.SupercapitalManufacturing
                        or StructureService.Copying
                        or StructureService.MaterialResearch
                        or StructureService.TimeResearch
                        or StructureService.Invention
            ),
            StructureFamily.Refinery => services.Any(s =>
                s
                    is StructureService.Reprocessing
                        or StructureService.MoonMining
                        or StructureService.CompositeReactions
                        or StructureService.BiochemicalReactions
                        or StructureService.HybridReactions
            ),
            _ => false,
        };
        double multiplier = matching ? 1 + roleBonus / 100 : 1;
        return checked((int)Math.Ceiling(amount * multiplier));
    }

    public static bool Operational(StructureState state) =>
        state
            is StructureState.ShieldVulnerable
                or StructureState.ArmorReinforced
                or StructureState.ArmorVulnerable
                or StructureState.OnlineDeprecated
                or StructureState.FobInvulnerable;

    public static bool CanDock(StructureProfile profile, StructureState state, int shipGroupId)
    {
        if (
            !profile.Dockable
            || state
                is StructureState.Unknown
                    or StructureState.Unanchored
                    or StructureState.Anchoring
                    or StructureState.AnchorVulnerable
                    or StructureState.DeployVulnerable
                    or StructureState.Destroyed
        )
        {
            return false;
        }
        // Freighters remain dockable as subcapitals. Only Keepstar-family citadels accept supercapitals.
        var hull = (HullClass)shipGroupId;
        bool supercapital = hull is HullClass.Titan or HullClass.Supercarrier;
        bool capital =
            supercapital
            || hull
                is HullClass.Dreadnought
                    or HullClass.Carrier
                    or HullClass.ForceAuxiliary
                    or HullClass.CapitalIndustrial
                    or HullClass.LancerDreadnought
                    or HullClass.CommandCarrier;
        return (profile.Family, profile.Size) switch
        {
            (StructureFamily.Citadel, StructureSize.ExtraLarge) => true,
            (StructureFamily.Citadel, StructureSize.Large) => !supercapital,
            (StructureFamily.EngineeringComplex, StructureSize.ExtraLarge) => !supercapital,
            (StructureFamily.Refinery, StructureSize.Large) => hull == HullClass.CapitalIndustrial || !capital,
            _ => !capital,
        };
    }

    public static void CheckServiceFit(StructureProfile structure, StructureServiceProfile module, int slot)
    {
        if (
            slot < FirstServiceSlot
            || slot >= FirstServiceSlot + structure.ServiceSlots
            || (module.AllowedGroups.Count > 0 || module.AllowedTypes.Count > 0)
                && !module.AllowedGroups.Contains(structure.GroupId)
                && !module.AllowedTypes.Contains(structure.TypeId)
        )
        {
            throw new InvalidDataException("The service module does not fit this structure or slot.");
        }
    }

    public static long AnchorDuration(StructureProfile profile, int hostileStrategicIndex = 0) =>
        (profile.Dockable ? AnchoringDuration : FlexAnchoringDuration) * (1 + hostileStrategicIndex);

    public static long Duration(long ticks, decimal speed)
    {
        Configuration.WorldTuningRules.ValidateRate(speed);
        return checked((long)decimal.Ceiling(ticks / speed));
    }

    public static Flight.SpacePosition DeploymentPosition(Flight.SpacePosition ship, double x, double z)
    {
        var absolute = new Flight.SpacePosition(x, ship.Y, z);
        double relativeDistance = Math.Sqrt(x * x + z * z);
        // The pinned UI has relative-offset and absolute-coordinate deployment paths.
        // Match evejs's range-based disambiguation, preferring relative when both are plausible.
        return absolute.DistanceTo(ship) <= PlacementRange && relativeDistance > PlacementRange
            ? absolute
            : new(ship.X + x, ship.Y, ship.Z + z);
    }

    public static long UnanchorDuration(StructureProfile profile) =>
        profile.Family == StructureFamily.MoonDrill ? MoonDrillUnanchoringDuration
        : profile.Dockable ? UnanchoringDuration
        : FlexAnchoringDuration;

    public static string Name(string name)
    {
        name = name.Trim();
        if (name.Length is 0 or > MaximumNameLength || name.Any(char.IsControl))
        {
            throw new InvalidDataException("Choose a structure name of 1 to 100 printable characters.");
        }
        return name;
    }
}
