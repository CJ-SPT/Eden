using System.Text.Json;
using System.Text.Json.Serialization;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Content;
using Eden.Gameplay.Defenses;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Fleets;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Information;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Repair;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Sovereignty;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Combat.Npcs;
using Eden.World.Defenses;
using Eden.World.Drones;
using Eden.World.Exploration;
using Eden.World.Flight;
using Eden.World.Inventory;
using Eden.World.Mining;
using Eden.World.Propulsion;
using Eden.World.Sovereignty;
using Eden.World.Thermal;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Fittings;

// Offline diagnostics only. Admission checks describe current production support,
// not native-client acceptance, supply availability or proof of every gameplay path.
internal static partial class ShipContentAudit
{
    private const int FormatVersion = 1;
    private const int AbyssalMetaGroup = 15;
    private const int OverloadEffectCategory = 5;
    private const int LegacyMiningForemanLinkGroup = 316;
    private const int LargeMicroJumpDrive = 4383;
    private const int MediumMicroJumpDrive = 33915;
    private static readonly CatalogDefinition<bool> s_restrictedModuleHulls = new(
        "audited-restricted-module-hulls",
        (catalog, module) =>
        {
            var restrictions = ShipFittingRestrictions.Read(catalog.FittingAttributes(module));
            var group = catalog.RequireItem(module).GroupId;
            IReadOnlySet<int> groups =
                group == AreaWeaponRules.ProjectorGroup ? new HashSet<int> { (int)HullClass.Supercarrier } : restrictions.Groups;
            return catalog.Definitions.Items.Values.Any(hull =>
                hull.CategoryId == (int)InventoryCategory.Ship
                && (groups.Contains(hull.GroupId) || restrictions.Types.Contains(hull.Id))
                && HullCatalog.CanAssemble(catalog, hull, hull.CategoryId)
            );
        }
    );

    internal static IReadOnlySet<InventoryCategory> Categories { get; } =
        new HashSet<InventoryCategory>
        {
            InventoryCategory.Ship,
            InventoryCategory.Module,
            InventoryCategory.Charge,
            InventoryCategory.Drone,
            InventoryCategory.Subsystem,
            InventoryCategory.StructureModule,
            InventoryCategory.Fighter,
        };

    internal static ShipContentCoverageReport Read(CatalogDbContext catalog)
    {
        using var scope = new CatalogReadScope().Begin();
        var categories = Categories.Select(category => (int)category).ToArray();
        var entries = catalog
            .Set<ItemType>()
            .Include(type => type.Group)
            .Where(type => categories.Contains(type.Group.CategoryId))
            .OrderBy(type => type.Id)
            .ToArray()
            .Where(type => catalog.Read(CatalogData.Client.Types, (long)type.Id)?.Published == 1)
            .Select(type => ReadEntry(catalog, type))
            .ToArray();
        var totals = entries
            .GroupBy(entry => new { entry.Category, entry.State })
            .OrderBy(group => group.Key.Category)
            .ThenBy(group => group.Key.State)
            .Select(group => new ContentCoverageTotal(group.Key.Category, group.Key.State, group.Count()))
            .ToArray();
        return new(FormatVersion, BuildContentPolicy.PinnedBuild, catalog.Definitions.Identity.SourceFingerprint, totals, entries);
    }

    private static ShipContentCoverageEntry ReadEntry(CatalogDbContext catalog, ItemType type)
    {
        var source = catalog.Require(CatalogData.Client.Types, (long)type.Id);
        var category = (InventoryCategory)type.Group.CategoryId;
        var roadmap = ShipContentRoadmap.Current;
        var milestone = roadmap.ForGroup(type.GroupId);
        List<ContentCapabilityCheck> checks = [];
        List<ContentCoverageIssue> issues = [];
        bool admitted = false;
        var effects = FittingCatalog.Effects(catalog, type.Id).Select(effect => (int)effect).Order().ToArray();
        if (category == InventoryCategory.Module && effects.Contains((int)DogmaEffect.AssaultDamageControl))
        {
            milestone = ShipContentMilestone.AdvancedDefenses;
        }
        if (category == InventoryCategory.StructureModule || roadmap.ExternalGroups.Contains(type.GroupId))
        {
            issues.Add(new(ContentSupportState.ExternalDependency, ShipContentMilestone.StaticCatalogClosure, ExternalReason(category)));
        }
        else if (
            (source.MetaGroupID == AbyssalMetaGroup && MutationCatalog.BaseType(catalog, type.Id) == type.Id)
            || roadmap.SpecialGroups.Contains(type.GroupId)
        )
        {
            issues.Add(
                new(
                    ContentSupportState.DeferredSpecial,
                    ShipContentMilestone.StaticCatalogClosure,
                    "No supported base item and matching effect program were found for this special profile."
                )
            );
        }
        else if (
            category == InventoryCategory.Module
            && RetiredMiningForemanLinks.IsModule(type.Id)
            && RetiredMiningForemanLinks.Replacement(type.Id) is int replacement
        )
        {
            bool convertsToBurst =
                type.GroupId == LegacyMiningForemanLinkGroup
                && FittingCatalog.DefaultEffect(catalog, type.Id) is null
                && FittingCatalog.Definition(catalog, type.Id) is null
                && FittingCatalog.Definition(catalog, replacement) is { Rack: ModuleRack.High }
                && FittingCatalog.DefaultEffect(catalog, replacement) == DogmaEffect.MiningForemanBurst
                && catalog.Read(CatalogData.Client.Types, (long)replacement)?.TechLevel == source.TechLevel;
            checks.Add(
                new(
                    ContentOperation.Operation,
                    convertsToBurst,
                    ShipContentMilestone.FleetServices,
                    $"The saved-world migration converts this retired link to Mining Foreman Burst type {replacement} of the same tier."
                )
            );
        }
        else if (category == InventoryCategory.Module && NpcIntegratedWeaponCatalog.IsIntegratedWeapon(type.Id))
        {
            if (NpcIntegratedWeaponCatalog.HasOperationalHost(catalog, type.Id) && FittingCatalog.Definition(catalog, type.Id) is null)
            {
                checks.Add(
                    new(
                        ContentOperation.Operation,
                        true,
                        ShipContentMilestone.WeaponMechanics,
                        "An admitted NPC host fires its catalog turret profile and reports this weapon type in space and combat history."
                    )
                );
            }
            else
            {
                issues.Add(
                    new(
                        ContentSupportState.EvidenceBlocked,
                        ShipContentMilestone.WeaponMechanics,
                        "An integrated weapon requires a verified NPC firing host and the NPC-only fitting boundary."
                    )
                );
            }
        }
        else if (roadmap.NonfunctionalTypes.Contains(type.Id))
        {
            issues.Add(
                new(
                    ContentSupportState.Nonfunctional,
                    ShipContentMilestone.StaticCatalogClosure,
                    "This published record has no supported operation in build 3662168."
                )
            );
        }
        else if (roadmap.UnverifiedGroups.Contains(type.GroupId) || category != InventoryCategory.Ship && milestone is null)
        {
            issues.Add(
                new(
                    ContentSupportState.EvidenceBlocked,
                    ShipContentMilestone.StaticCatalogClosure,
                    "No verified operational family classification. Review this entry; do not infer support from publication."
                )
            );
        }
        else
        {
            try
            {
                admitted = category switch
                {
                    InventoryCategory.Ship => Hull(
                        catalog,
                        type,
                        source.TechLevel is long tech ? checked((int)tech) : null,
                        checks,
                        issues
                    ),
                    InventoryCategory.Module => Module(catalog, type, milestone!.Value, checks),
                    InventoryCategory.Charge => Charge(catalog, type, milestone!.Value, checks),
                    InventoryCategory.Drone => Drone(catalog, type, milestone!.Value, checks),
                    InventoryCategory.Subsystem => Subsystem(catalog, type, milestone!.Value, checks),
                    _ => false,
                };
                if (checks.Count == 0)
                {
                    checks.Add(new(ContentOperation.Operation, false, milestone!.Value, "No production operation owner for this profile."));
                }
                if (effects.Length != PassiveCatalog.Effects(catalog, type.Id).Count)
                {
                    issues.Add(
                        new(
                            ContentSupportState.EvidenceBlocked,
                            milestone ?? ShipContentMilestone.FittingCapabilities,
                            "One or more declared dogma effects have no catalog definition."
                        )
                    );
                }
            }
            catch (InvalidDataException error)
            {
                issues.Add(new(ContentSupportState.EvidenceBlocked, milestone ?? ShipContentMilestone.FittingCapabilities, error.Message));
            }
        }
        // A later role/bonus error must not erase an earlier successful admission check.
        admitted =
            checks
                .FirstOrDefault(check =>
                    check.Operation is ContentOperation.Assembly or ContentOperation.Fitting or ContentOperation.ChargeLoading
                )
                ?.Implemented
            ?? admitted;
        return new(
            type.Id,
            type.Name,
            type.GroupId,
            type.Group.Name,
            category,
            source.TechLevel is long level ? checked((int)level) : null,
            source.MetaGroupID is long meta ? checked((int)meta) : null,
            admitted,
            State(checks, issues),
            effects,
            checks,
            issues
        );
    }

    private static ContentSupportState State(IReadOnlyList<ContentCapabilityCheck> checks, IReadOnlyList<ContentCoverageIssue> issues)
    {
        if (issues.Count != 0)
        {
            return issues[0].State;
        }
        return checks.All(check => check.Implemented) ? ContentSupportState.Complete
            : checks.Any(check => check.Implemented) ? ContentSupportState.Partial
            : ContentSupportState.Planned;
    }

    private static string ExternalReason(InventoryCategory category) =>
        category switch
        {
            InventoryCategory.StructureModule => "Player-structure equipment is outside the ship-role program.",
            InventoryCategory.Fighter => "Structure fighter operations require the separate player-structure program.",
            _ => "Structure, moon-survey or sovereignty outcomes require separate world systems.",
        };

    private static bool Hull(
        CatalogDbContext catalog,
        ItemType type,
        int? tech,
        List<ContentCapabilityCheck> checks,
        List<ContentCoverageIssue> issues
    )
    {
        var hullClass = (HullClass)type.GroupId;
        var milestone = ShipContentRoadmap.ForHull(hullClass, tech);
        if (hullClass == HullClass.Capsule)
        {
            bool recoverable = CapsuleCatalog.Supports(catalog, type);
            checks.Add(
                new(
                    ContentOperation.Operation,
                    recoverable,
                    milestone,
                    "Ship boarding and loss settlement use the active clone's capsule profile."
                )
            );
            return recoverable;
        }
        bool admitted = HullCatalog.CanAssemble(catalog, type, type.Group.CategoryId);
        checks.Add(new(ContentOperation.Assembly, admitted, milestone, "HullCatalog.CanAssemble / HullSupportRules.CanAssemble"));
        bool bonuses = HullCatalog.UsesCatalogBonuses(catalog, type.Id);
        checks.Add(
            new(ContentOperation.Bonuses, bonuses, milestone, "HullCatalog.UsesCatalogBonuses; tech-level admission remains explicit.")
        );
        var capabilities = HullCatalog.Capabilities(catalog, type.Id);
        var roles = capabilities
            .GroupBy(effect => effect.Capability)
            .ToDictionary(group => group.Key, group => bonuses && group.All(effect => effect.Operational));
        bool capitalServices = admitted && CapitalTravelRules.RestrictedCapital(type.GroupId);
        foreach (var role in HullBonusRules.DeferredRoles(type.Id, hullClass))
        {
            roles[role] =
                admitted
                && role switch
                {
                    HullCapability.BreacherPods or HullCapability.Bombs => true,
                    HullCapability.MiningCrystals => CanUseMiningCrystal(
                        MiningLaserType.ModulatedStripMinerII,
                        MiningCrystalRules.SimpleTypeAOne
                    ),
                    HullCapability.DeepCoreMining => CanUseMiningCrystal(
                        MiningLaserType.ModulatedDeepCoreStripMinerII,
                        MiningCrystalRules.MercoxitTypeAOne
                    )
                        && MiningDefinitions.IsDeepCore(catalog.FittingAttributes((int)MiningLaserType.ModulatedDeepCoreStripMinerII))
                        && catalog.FittingType(MiningPollutionRules.TypeId)?.GroupId == MiningPollutionRules.GroupId,
                    HullCapability.Probes when type.Id == (int)TechOneHullType.Zephyr => CanFit(ProbeScanRules.PrototypeIrisLauncher)
                        && ProbeCatalog.Launcher(catalog, ProbeScanRules.PrototypeIrisLauncher, ProbeScanRules.LauncherGroup),
                    HullCapability.Hacking when type.Id == (int)TechOneHullType.Echelon => CanFit(HackingRules.PurloinedSanshaAnalyzer)
                        && HackingCatalog.Supported(catalog, HackingRules.PurloinedSanshaAnalyzer, HackingRules.AnalyzerGroup),
                    HullCapability.Interdiction => hullClass is HullClass.Interdictor or HullClass.HeavyInterdictionCruiser,
                    HullCapability.CommandBursts => roles.GetValueOrDefault(role),
                    HullCapability.ShipModes when hullClass == HullClass.Marauder => CapitalModeCatalog.Supported(
                        catalog,
                        CapitalModeRules.BastionOne
                    ),
                    HullCapability.CynosuralFields when hullClass == HullClass.BlackOps => roles.GetValueOrDefault(role)
                        && CanFit(CapitalTravelRules.CovertGenerator),
                    HullCapability.MicroJumpDrives => CanUseMicroJumpDrive(LargeMicroJumpDrive)
                        || CanUseMicroJumpDrive(MediumMicroJumpDrive),
                    HullCapability.MicroJumpFields when hullClass == HullClass.CommandDestroyer => SpatialModuleCatalog.Supported(
                        catalog,
                        SpatialModuleRules.SubcapitalField,
                        SpatialModuleRules.MicroJumpFieldGroup
                    ),
                    _ => false,
                };
        }
        if (TacticalStanceRules.Supports(type.Id))
        {
            roles[HullCapability.ShipModes] = admitted && TacticalStanceCatalog.Supports(catalog, type.Id);
        }
        var attributes = catalog.FittingAttributes(type.Id);
        // These capital modifiers belong to the specialized operation owners, outside the passive hull graph.
        if (capitalServices && roles.ContainsKey(HullCapability.Entosis))
        {
            roles[HullCapability.Entosis] = attributes.GetValueOrDefault(EntosisCatalog.DurationMultiplier) > 0;
        }
        if (type.GroupId == EntosisRules.InterceptorGroup && roles.GetValueOrDefault(HullCapability.Entosis))
        {
            roles[HullCapability.Entosis] = EntosisCatalog.CpuModifier(catalog, EntosisRules.LinkOne) is not null;
        }
        if (admitted && roles.ContainsKey(HullCapability.IndustrialCores))
        {
            roles[HullCapability.IndustrialCores] = CapitalModeRules
                .Types.ToArray()
                .Any(core =>
                    CapitalModeRules.Effect(core) is { } effect
                    && CapitalModeRules.IsIndustrialCore(effect)
                    && CapitalModeRules.CanActivate(effect, type.GroupId)
                    && CanFit(core)
                    && CapitalModeCatalog.Supported(catalog, core)
                );
        }
        if (attributes.GetValueOrDefault(DogmaAttributeId.DroneCapacity) > 0)
        {
            roles[HullCapability.CombatDrones] =
                DroneRules.SupportsHull(type.Id) && (!roles.TryGetValue(HullCapability.CombatDrones, out bool implemented) || implemented);
        }
        AddBay(InventoryFlag.ShipMaintenanceBay, HullCapability.FleetRefitting);
        AddBay(InventoryFlag.FleetHangar, HullCapability.FleetAccess);
        AddBay(InventoryFlag.FrigateEscapeBay, HullCapability.FrigateEscapeRecovery);
        foreach (var (role, implemented) in roles.OrderBy(pair => pair.Key))
        {
            if (role == HullCapability.Unclassified)
            {
                string ids = string.Join(
                    ", ",
                    capabilities.Where(effect => effect.Capability == role).Select(effect => effect.EffectId).Order()
                );
                issues.Add(
                    new(
                        ContentSupportState.EvidenceBlocked,
                        ShipContentMilestone.FittingCapabilities,
                        "Unclassified hull modifier effects: " + ids + ". Their operational owners need evidence."
                    )
                );
            }
            string evidence = role switch
            {
                HullCapability.Entosis when capitalServices => "PilotEntosisStore uses the pinned capital duration and assistance rules.",
                HullCapability.Entosis when type.GroupId == EntosisRules.InterceptorGroup =>
                    "Pinned Entosis CPU penalty and PilotEntosisStore's interceptor activation restriction.",
                HullCapability.IndustrialCores =>
                    "CapitalModeCatalog and PilotCapitalTravelStore apply the hull's eligible paid core cycle.",
                HullCapability.CynosuralFields when hullClass == HullClass.BlackOps => "Pinned covert cyno fitting and module duration.",
                HullCapability.FleetRefitting => "PilotShipSharingStore provides mobile fitting from the catalog ship maintenance bay.",
                HullCapability.FleetAccess => "PilotShipSharingStore uses the fleet hangar capacity and sharing permissions.",
                HullCapability.MiningCrystals => "Fitting and mining catalogs validate the eligible strip miner and its ore crystals.",
                HullCapability.DeepCoreMining =>
                    "The pinned deep core strip miner fits, loads Mercoxit crystals and can create pollution clouds.",
                HullCapability.Probes when type.Id == (int)TechOneHullType.Zephyr =>
                    "The hull's Prototype Iris Probe Launcher is supported.",
                HullCapability.Hacking when type.Id == (int)TechOneHullType.Echelon =>
                    "The hull's Purloined Sansha Data Analyzer is supported.",
                HullCapability.SurveyProbes => "Moon survey uses the fitted probe's flight duration after the hull and skill effects.",
                HullCapability.BoosterTraits => "The fitting graph applies hull bonuses to the active booster's rolled side effects.",
                _ => "HullCatalog.Capabilities / HullBonusRules.DeferredRoles / DroneRules.SupportsHull / catalog bay attributes",
            };
            checks.Add(new(ContentOperation.Role, implemented, ShipContentRoadmap.ForRole(role), evidence, role));
        }
        if (bonuses)
        {
            _ = HullCatalog.Modifiers(catalog, type.Id);
        }
        return admitted;

        bool CanUseMicroJumpDrive(int drive) =>
            SpatialModuleCatalog.Supported(catalog, drive, SpatialModuleRules.MicroJumpGroup) && CanFit(drive);

        bool CanFit(int module) =>
            catalog.FittingType(module) is not null
            && InventoryDefinitions.CanFitShip(catalog.FittingAttributes(module), type.Id, type.GroupId);

        bool CanUseMiningCrystal(MiningLaserType miner, int crystal) =>
            CanFit((int)miner)
            && FittingCatalog.Definition(catalog, (int)miner) is not null
            && catalog.FittingType(crystal) is { } charge
            && MiningCrystalRules.Compatible(catalog.FittingAttributes((int)miner), charge.GroupId)
            && MiningCrystalCatalog.Supported(catalog, crystal, charge.GroupId);

        void AddBay(InventoryFlag bay, HullCapability role)
        {
            if (ShipHoldRules.Definition((int)bay) is { } hold && attributes.GetValueOrDefault(hold.CapacityAttribute) > 0)
            {
                roles[role] = admitted;
            }
        }
    }

    private static bool Module(CatalogDbContext catalog, ItemType type, ShipContentMilestone milestone, List<ContentCapabilityCheck> checks)
    {
        bool admitted = FittingCatalog.Definition(catalog, type.Id) is not null;
        checks.Add(new(ContentOperation.Fitting, admitted, milestone, "FittingCatalog.Definition; invokes the owning family validator."));
        if (!admitted)
        {
            return false;
        }
        if (InventoryDefinitions.IsMiningGroup(type.GroupId) && MiningDefinitions.IsDeepCore(catalog.FittingAttributes(type.Id)))
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    catalog.FittingType(MiningPollutionRules.TypeId)?.GroupId == MiningPollutionRules.GroupId,
                    ShipContentMilestone.Mining,
                    "Paid Mercoxit cycles can create a resident pollution cloud using the pinned field profile.",
                    HullCapability.DeepCoreMining
                )
            );
        }
        if (type.GroupId == AreaWeaponRules.ProjectorGroup)
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    catalog.Definition(s_restrictedModuleHulls, type.Id),
                    ShipContentMilestone.Supercapitals,
                    "Paid projector programs, native point targeting and an admitted eligible supercarrier."
                )
            );
        }
        var effects = PassiveCatalog.Effects(catalog, type.Id);
        bool rig = RigRules.Groups.Contains(type.GroupId);
        var moduleAttributes = catalog.FittingAttributes(type.Id);
        if (type.GroupId == EntosisRules.ModuleGroup)
        {
            _ = EntosisCatalog.Module(moduleAttributes, 1);
        }
        checks.Add(
            new(
                ContentOperation.Operation,
                true,
                milestone,
                type.GroupId switch
                {
                    EntosisRules.ModuleGroup => "PilotEntosisStore pays the pinned capacitor and fuel costs for sovereignty capture.",
                    ProbeScanRules.SurveyLauncherGroup => "PilotProbeScanningStore launches loaded probes for timed moon surveys.",
                    _ when rig => "RigCatalog.Supported / PassiveCatalog.Parse; fitted modifiers admitted.",
                    _ => "FittingCatalog.Definition admits an implemented active family or fully parsed passive profile.",
                }
            )
        );
        if (effects.Any(effect => effect.EffectCategory == OverloadEffectCategory))
        {
            string evidence = "Unverified overload calculation profile.";
            bool overheating = OverloadCatalog.Definition(catalog, type.Id) is not null;
            if (overheating)
            {
                evidence = type.GroupId switch
                {
                    SmartbombRules.Group => "Each paid untargeted pulse registers its shortened heat cycle.",
                    CombatDefinitions.EnergyWeaponGroup or CombatDefinitions.HybridWeaponGroup or CombatDefinitions.ProjectileWeaponGroup =>
                        "Single and grouped turrets pay the native overload rate or damage with their rack heat.",
                    CapacitorBoosterDefinitions.Group => "Injection spends a booster charge and registers its shortened heat cycle.",
                    HardenerDefinitions.ShieldGroup
                    or HardenerDefinitions.ArmorGroup
                    or HardenerDefinitions.CapitalShieldGroup
                    or HardenerDefinitions.CapitalArmorGroup =>
                        "Paid overload modifies active resistances until the hardener stops or its deadline expires.",
                    HardenerDefinitions.ReactiveArmorGroup => "Each paid reactive cycle uses the native overload duration and rack heat.",
                    _ when SupportModuleDefinitions.Effect(type.GroupId) is not null =>
                        "The paid local support cycle applies overload to the active fitting graph until stop or expiry.",
                    _ when MissileDefinitions.LauncherGroups.Contains(type.GroupId) =>
                        "Single and banked missile launches commit ammunition, cooldowns and rack heat together.",
                    _ => "The fitted module's overload program validates.",
                };
            }
            checks.Add(
                new(
                    ContentOperation.Overheating,
                    overheating,
                    ShipContentMilestone.Overheating,
                    evidence
                        + (
                            overheating
                                ? " Native controls, paid cycles, resident heat damage and burnout are implemented."
                                : " Overheating remains unavailable for this unverified profile."
                        )
                )
            );
        }
        AddDroneConsumers(effects, rig, checks);
        if (
            type.GroupId == (int)MissileLauncherGroup.RapidTorpedo
            || CombatDefinitions.IsSupportedAmmoTurret(type.GroupId, moduleAttributes)
                && (
                    CombatDefinitions.IsDreadnoughtWeapon(moduleAttributes)
                    || moduleAttributes.GetValueOrDefault(DogmaAttributeId.CanFitShipType1) == CombatDefinitions.ZirnitraType
                )
        )
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    catalog.Definition(s_restrictedModuleHulls, type.Id),
                    ShipContentMilestone.CapitalModes,
                    "Fitting and firing are implemented on admitted hulls matching the pinned type and group restrictions."
                )
            );
        }
        if (effects.Any(e => e.EffectID == (int)DogmaEffect.AssaultDamageControl))
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    AssaultDamageControlCatalog.ConsumersAdmitted(catalog),
                    ShipContentMilestone.TechTwoSubcapitals,
                    "AssaultDamageControlCatalog.ConsumersAdmitted checks every published eligible assault frigate/cruiser and Herald."
                )
            );
        }
        if (type.GroupId == CapacitorWarfareRules.NeutralizerGroup)
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    NpcCapacitorRules.SupportsRepairSuppression(moduleAttributes),
                    ShipContentMilestone.EnergyAndRemoteSupport,
                    "Paid neutralizer cycles use the pinned entity capacitor level modifiers to suppress NPC local repairs."
                )
            );
        }
        if (type.GroupId == (int)InformationGroup.TractorBeam && InventoryDefinitions.RequiresSpecificShip(moduleAttributes))
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    catalog.Definition(s_restrictedModuleHulls, type.Id),
                    ShipContentMilestone.IndustrialCommand,
                    "PilotInformationStore pays the pinned tractor cycle on an admitted hull matching the fitting restrictions."
                )
            );
        }
        if (rig && milestone is ShipContentMilestone.Exploration or ShipContentMilestone.InformationAndSalvage)
        {
            const int salvageAccessEffect = 2794;
            bool salvage = effects.Any(e => e.EffectID == salvageAccessEffect);
            var modifiers = RigCatalog.Modifiers(catalog, type.Id);
            bool probes = modifiers.Any(m => m.Attribute is DogmaAttributeId.ProbeStrength or DogmaAttributeId.ProbeDeviation);
            bool hacking = modifiers.Any(m => m.Attribute is DogmaAttributeId.VirusCoherence or DogmaAttributeId.VirusStrength);
            bool scanDuration = HasFittedModifier(DogmaAttributeId.Duration, (int)FittingSkill.CpuManagement);
            bool miningYield = HasFittedModifier(DogmaAttributeId.MiningAmount, MiningDefinitions.DeepCoreMiningSkill);
            bool iceDuration = HasFittedModifier(DogmaAttributeId.Duration, (int)MiningSkill.IceHarvesting);
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    salvage || probes || hacking || scanDuration || miningYield || iceDuration,
                    miningYield || iceDuration ? ShipContentMilestone.Mining
                        : scanDuration ? ShipContentMilestone.InformationAndSalvage
                        : milestone,
                    salvage ? "Salvage Tackle feeds the paid salvager's additive access chance."
                        : probes ? "Scanning rig modifiers feed authoritative probe strength and deviation."
                        : hacking ? "Analyzer rigs feed the authoritative hacking virus profile."
                        : scanDuration ? "Signal Focusing Kits reduce the paid duration of cargo and ship scanner cycles."
                        : miningYield ? "The paid deep-core mining cycle uses the rig's fitted mining yield."
                        : iceDuration ? "The paid ice harvesting cycle uses the rig's fitted duration."
                        : "No supported consumer for this rig profile."
                )
            );

            bool HasFittedModifier(DogmaAttributeId attribute, int skill) =>
                modifiers.Any(m =>
                    m is { Domain: ModifierDomain.Ship, Selector: ModifierSelector.RequiredSkill, Operation: DogmaOperation.PostPercent }
                    && m.Attribute == attribute
                    && m.SelectionId == skill
                );
        }
        return true;
    }

    private static void AddDroneConsumers(IReadOnlyList<ClientDogmaeffects> effects, bool rig, List<ContentCapabilityCheck> checks)
    {
        HashSet<ShipContentMilestone> consumers = [];
        bool fighterModifiersSupported = true;
        foreach (var (effect, source) in effects.SelectMany(effect => (effect.ModifierInfo ?? []).Select(source => (effect, source))))
        {
            if (source.Domain != "charID" || source.ModifiedAttributeID is not long attribute)
            {
                continue;
            }
            var selector = source.Func switch
            {
                "OwnerRequiredSkillModifier" => ModifierSelector.OwnerRequiredSkill,
                "ItemModifier" => ModifierSelector.Item,
                _ => (ModifierSelector?)null,
            };
            if (selector is null)
            {
                continue;
            }
            var capability = HullBonusRules.Capability(
                new(ModifierDomain.Character, selector.Value, (int?)source.SkillTypeID, (DogmaAttributeId)attribute)
            );
            ShipContentMilestone? consumer =
                source.SkillTypeID == DroneEquipmentRules.FighterOperationSkill
                    ? ShipContentMilestone.Fighters
                    : capability switch
                    {
                        HullCapability.CombatDrones => ShipContentMilestone.CombatDrones,
                        HullCapability.MiningDrones => ShipContentMilestone.Mining,
                        HullCapability.UtilityDrones => ShipContentMilestone.UtilityDrones,
                        _ => null,
                    };
            // The stasis rig selects utility drones through Drone Navigation.
            if (source.SkillTypeID == (int)DroneSkill.DroneNavigation && attribute == (int)DogmaAttributeId.SpeedFactor)
            {
                consumer = ShipContentMilestone.UtilityDrones;
            }
            if (consumer is { } stage)
            {
                consumers.Add(stage);
                if (stage == ShipContentMilestone.Fighters)
                {
                    fighterModifiersSupported &=
                        selector == ModifierSelector.OwnerRequiredSkill
                        && DroneEquipmentRules.SupportsOwnerModifier(DroneEquipmentRules.FighterOperationSkill, (DogmaAttributeId)attribute)
                        && effect.EffectCategory is long phase
                        && PassiveCatalog.Parse(source, phase, rig: rig) is not null;
                }
            }
        }
        foreach (var stage in consumers.Order())
        {
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    stage != ShipContentMilestone.Fighters || fighterModifiersSupported,
                    stage,
                    stage == ShipContentMilestone.Fighters
                        ? fighterModifiersSupported
                            ? "DroneCatalog.Skilled applies fitted owner modifiers to fighter weapons, speed and shields."
                            : "Unsupported fitted fighter modifier."
                        : "DroneCatalog.Skilled / FittingCalculation; deployed combat, mining and utility drones consume these effects."
                )
            );
        }
    }

    private static bool Charge(CatalogDbContext catalog, ItemType type, ShipContentMilestone milestone, List<ContentCapabilityCheck> checks)
    {
        if (type.GroupId == (int)HoldCargoGroup.SurveyProbe)
        {
            return SurveyCharge(catalog, type, milestone, checks);
        }
        if (StructureChargeConsumer((HoldCargoGroup)type.GroupId) is { } consumer)
        {
            return StandupCharge(catalog, type, milestone, checks, consumer.TypeId, consumer.Effect);
        }
        bool admitted = AmmunitionCatalog.Supported(catalog, type.Id, type.GroupId);
        checks.Add(new(ContentOperation.ChargeLoading, admitted, milestone, "AmmunitionCatalog.Supported; shared with real loading."));
        if (type.GroupId == AncillaryRepairRules.PasteGroup && admitted)
        {
            bool repair = NaniteRepairCatalog.PastePrice(catalog, type.Id) is not null;
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    repair,
                    ShipContentMilestone.Overheating,
                    repair
                        ? "PilotNaniteRepairStore spends cargo paste on module repairs. Ancillary armor repairers consume loaded paste."
                        : "Ancillary fuel is admitted. Paid module repair requires the recognized paste type and a positive catalog price."
                )
            );
        }
        return admitted;
    }

    private static bool Drone(CatalogDbContext catalog, ItemType type, ShipContentMilestone milestone, List<ContentCapabilityCheck> checks)
    {
        bool admitted;
        try
        {
            _ = DroneCatalog.Profile(catalog, type.Id);
            admitted = true;
        }
        catch (InvalidDataException)
        {
            admitted = false;
        }
        checks.Add(
            new(ContentOperation.Operation, admitted, milestone, "DroneCatalog.Profile; launch still requires an admitted drone hull.")
        );
        if (UtilityDroneRules.RequiresRorqual(MutationCatalog.BaseType(catalog, type.Id)))
        {
            var hull = catalog.FittingType(UtilityDroneRules.Rorqual);
            checks.Add(
                new(
                    ContentOperation.ConsumerCoverage,
                    hull is not null && HullCatalog.CanAssemble(catalog, hull, hull.CategoryId),
                    ShipContentMilestone.IndustrialCommand,
                    "The drone launches only from an admitted Rorqual."
                )
            );
        }
        return admitted;
    }

    private static bool Subsystem(
        CatalogDbContext catalog,
        ItemType type,
        ShipContentMilestone milestone,
        List<ContentCapabilityCheck> checks
    )
    {
        var part = SubsystemCatalog.Read(catalog, type.Id);
        var hull = part is null ? null : catalog.FittingType(part.Fitting.HullTypeId);
        bool admitted = hull is not null && HullCatalog.CanAssemble(catalog, hull, hull.CategoryId);
        checks.Add(new(ContentOperation.Fitting, admitted, milestone, "SubsystemCatalog verifies matching hull and subsystem flag."));
        checks.Add(
            new(ContentOperation.Operation, admitted, milestone, "Resident fitting applies the equipped subsystem's Dogma effects.")
        );
        return admitted;
    }

    internal static string Serialize(ShipContentCoverageReport report)
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
        options.Converters.Add(new JsonStringEnumConverter());
        return JsonSerializer.Serialize(report, options) + "\n";
    }

    internal static void Export(string catalogPath, string output)
    {
        if (string.Equals(Path.GetFullPath(catalogPath), Path.GetFullPath(output), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Coverage output must not overwrite the catalog.");
        }
        using CatalogDbContext catalog = new(catalogPath);
        CatalogSources.CheckBuild(catalog);
        File.WriteAllText(output, Serialize(Read(catalog)));
    }
}
