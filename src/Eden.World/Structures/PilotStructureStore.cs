using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Sovereignty;
using Eden.World.Storage;

namespace Eden.World.Structures;

[Injectable]
internal sealed partial class PilotStructureStore(
    WorldDatabase database,
    TimeProvider clock,
    Eden.Gameplay.Sovereignty.IPilotEntosis? entosis = null,
    StarbaseOptions? starbases = null
)
    : IPilotStructures,
        IStructureContacts,
        IMoonExtractions,
        IStructureGameMaster,
        IMoonExtractionGameMaster,
        IUpwellCloneFees,
        IMetenoxHarvesting
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    private StructureResult Mutate(
        long pilotId,
        long? structureId,
        long? sourceId,
        Func<WorldAction, CatalogDbContext, long, StructureSnapshot> action
    ) =>
        Execute(
            (world, catalog, now) =>
            {
                var before = AffectedInventory(world, catalog, pilotId, structureId, sourceId);
                var structure = action(world, catalog, now);
                world.SaveChanges();
                var after = AffectedInventory(world, catalog, pilotId, structure.Id, sourceId);
                var changes = before
                    .Keys.Union(after.Keys)
                    .Order()
                    .Where(id => before.GetValueOrDefault(id) != after.GetValueOrDefault(id))
                    .Select(id => new InventoryChange(
                        after.GetValueOrDefault(id) ?? before[id] with { Quantity = 0 },
                        before.GetValueOrDefault(id)
                    ))
                    .ToArray();
                return new StructureResult(structure, changes);
            },
            pilotId: pilotId,
            structureId: structureId
        );

    private static Dictionary<long, InventoryItem> AffectedInventory(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long? structureId,
        long? sourceId
    )
    {
        IEnumerable<OwnedItem> items = world.Filter<OwnedItem>(i => i.OwnerId == pilotId);
        if (structureId is long location)
        {
            items = items.Concat(world.Filter<OwnedItem>(i => i.LocationId == location));
        }
        if (sourceId is long source && world.Filter<OwnedItem>(i => i.Id == source).SingleOrDefault() is { } item)
        {
            items = items.Append(item);
        }
        return items.DistinctBy(i => i.Id).Select(i => PilotInventoryStore.Read(catalog, i)).ToDictionary(i => i.Id);
    }

    private T Execute<T>(
        Func<WorldAction, CatalogDbContext, long, T> action,
        int? systemId = null,
        long? pilotId = null,
        long? structureId = null
    )
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        int? ResolveSystem(WorldAction world) => systemId ?? (structureId is long id ? world.Structure(id)?.SystemId : null);
        using var scope = new WorldActionScope(
            database,
            select: world =>
            {
                int? selectedSystem = ResolveSystem(world);
                return new(
                    pilots: pilotId is long pilot ? [pilot] : [],
                    systems: selectedSystem is int system ? [system]
                        : structureId is null ? world.StructureMissileSystems
                        : []
                );
            }
        );
        var world = scope.World;
        long now = Now;
        int? selectedSystem = ResolveSystem(world);
        if (selectedSystem.HasValue || structureId is null)
        {
            Advance(world, catalog, now, selectedSystem);
        }
        var result = action(world, catalog, now);
        scope.Commit();
        return result;
    }

    private static Pilot Pilot(WorldAction world, long id) => world.Filter<Pilot>(p => p.Id == id).Single();

    internal static SavedStructure Require(WorldDbContext world, long id) => Require(new SqlWorldAction(world), id);

    internal static bool Access(WorldDbContext world, SavedStructure structure, long pilotId) =>
        Access(new SqlWorldAction(world), structure, pilotId);

    internal static SavedStructure Require(WorldAction world, long id) =>
        world.Set<SavedStructure>().Find(id) is { State: not StructureState.Destroyed } structure
            ? structure
            : throw new InvalidDataException("The structure is unavailable.");

    internal static Pilot Manage(WorldAction world, SavedStructure structure, long pilotId)
    {
        if (
            (
                structure.TypeId == Eden.Gameplay.Sovereignty.EntosisRules.HubTypeId
                || structure.TypeId == Eden.Gameplay.Sovereignty.SovereigntyResourceRules.SkyhookTypeId
                    && world.Set<Eden.Data.World.Sovereignty.SavedSovereigntySkyhook>().Find(structure.Id) is not null
            )
            && structure.State != StructureState.Unanchored
        )
        {
            throw new InvalidDataException("Sovereignty hubs use their own management and territorial-conflict lifecycle.");
        }
        var pilot = Pilot(world, pilotId);
        var corporation = world.Set<SavedCorporation>().Find(structure.CorporationId);
        if (
            corporation is null
            || pilot.CorporationId != corporation.Id
            || !CorporationRoleStore.Effective(world, pilotId, corporation).Roles.Has(CorporationRole.StationManager)
        )
        {
            throw new InvalidDataException("Your corporation's Station Manager or Director authority is required.");
        }
        return pilot;
    }

    internal static bool Access(WorldAction world, SavedStructure structure, long pilotId)
    {
        var pilot = world.Pilots.Find(pilotId);
        if (pilot is null)
        {
            return false;
        }
        if (StructureAccessProfileStore.Grants(world, structure, pilotId, StructureSetting.CanDock) is bool profileAccess)
        {
            return profileAccess;
        }
        var entries = world.Filter<SavedStructureAccess>(a => a.StructureId == structure.Id).ToArray();
        if (entries.FirstOrDefault(a => a.MemberId == pilotId) is { } individual)
        {
            return individual.Allowed;
        }
        if (entries.FirstOrDefault(a => a.MemberId == pilot.CorporationId) is { } corporation)
        {
            return corporation.Allowed;
        }
        if (
            world is EconomyTransaction
            && world.Set<SavedAllianceMember>().Find(pilot.CorporationId) is { } membership
            && entries.FirstOrDefault(a => a.MemberId == membership.AllianceId) is { } alliance
        )
        {
            return alliance.Allowed;
        }
        return pilot.CorporationId == structure.CorporationId || structure.PublicAccess;
    }

    internal static bool ServiceAccess(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long pilotId,
        StructureSetting? setting = null
    ) =>
        (
            setting is { } required
                ? StructureAccessProfileStore.Grants(world, structure, pilotId, required) ?? Access(world, structure, pilotId)
                : Access(world, structure, pilotId)
        )
        && world.Pilots.Find(pilotId) is { } pilot
        && Eden.World.FactionWarfare.MilitiaEnlistmentStore.CanUseStructureServices(world, catalog, pilot, structure.SystemId);

    internal static StructureSnapshot Snapshot(WorldAction world, CatalogDbContext catalog, SavedStructure structure, long now = 0)
    {
        var profile = StructureCatalog.Require(catalog, structure.TypeId);
        var fitting = world is EconomyTransaction ? StructureEquipmentPersistence.Read(world, catalog, structure) : null;
        if (fitting is not null)
        {
            profile = profile with
            {
                Cpu = fitting.Attributes.GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.CpuOutput),
                Power = fitting.Attributes.GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.PowerOutput),
                Shield = fitting.Attributes.GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.ShieldCapacity),
                Armor = fitting.Attributes.GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.ArmorHitPoints),
                Hull = fitting.Attributes.GetValueOrDefault(Eden.Gameplay.Dogma.DogmaAttributeId.StructureHitPoints),
            };
        }
        var modules = world
            .Filter<SavedStructureService>(m => m.StructureId == structure.Id)
            .OrderBy(m => m.Slot)
            .AsEnumerable()
            .Select(m =>
            {
                int typeId = world.Set<OwnedItem>().Find(m.ItemId)!.TypeId;
                var service = StructureCatalog.ReadService(catalog, typeId);
                return new StructureModule(m.ItemId, typeId, m.Slot, m.Online, m.NextFuelAt)
                {
                    HourlyFuel = service is null ? null : AdjustedFuel(catalog, profile, service, service.HourlyFuel),
                };
            })
            .ToArray();
        HashSet<StructureService> services = [];
        if (profile.Dockable && StructureRules.CanDock(profile, structure.State, 0))
        {
            services.UnionWith([StructureService.Docking, StructureService.Insurance, StructureService.Offices]);
            if (structure.HasCore)
            {
                services.UnionWith([StructureService.Fitting, StructureService.Repair]);
            }
        }
        if (StructureRules.Operational(structure.State))
        {
            foreach (var module in modules.Where(m => m.Online))
            {
                services.UnionWith(StructureCatalog.Service(catalog, module.TypeId).Services.Where(StructureRules.ServiceImplemented));
            }
        }
        if (
            services.Overlaps([
                StructureService.BasicManufacturing,
                StructureService.CapitalManufacturing,
                StructureService.SupercapitalManufacturing,
            ])
        )
        {
            services.UnionWith([StructureService.Manufacturing, StructureService.Industry]);
        }
        if (
            services.Overlaps([
                StructureService.TimeResearch,
                StructureService.MaterialResearch,
                StructureService.Copying,
                StructureService.Invention,
            ])
        )
        {
            services.UnionWith([StructureService.Laboratory, StructureService.Industry]);
        }
        if (
            services.Overlaps([
                StructureService.CompositeReactions,
                StructureService.HybridReactions,
                StructureService.BiochemicalReactions,
            ])
        )
        {
            services.UnionWith([StructureService.Reactions, StructureService.Industry]);
        }
        var battle = world is EconomyTransaction ? StructureBattlePersistence.Read(world, catalog, structure) : null;
        var controller = Eden.World.Runtime.LiveWorld.Find(world.WorldPath)?.StructureControllers.GetValueOrDefault(structure.Id);
        return new(
            structure.Id,
            profile,
            structure.Name,
            structure.Description,
            structure.CorporationId,
            structure.SystemId,
            new(structure.X, structure.Y, structure.Z),
            structure.Yaw,
            structure.State,
            structure.StateEndsAt,
            structure.UnanchorAt,
            structure.HasCore,
            structure.PublicAccess,
            structure.LowPowerAt,
            modules,
            services.Order().ToArray(),
            structure.MoonId,
            structure.StateStartedAt,
            structure.ReinforceWeekday,
            structure.ReinforceHour
        )
        {
            AccessProfileId = StructureAccessProfileStore.ForStructure(world, structure),
            PendingReinforcement = ReadPendingReinforcement(structure),
            Capacitor = fitting is null ? null : StructureEnergy.Read(world, structure.Id, fitting.Attributes, now).Charge,
            Fitting = fitting,
            Magazines = world is EconomyTransaction ? Magazines(world, structure) : [],
            EngineeringCostMultiplier = controller is null
                ? 1
                : StructureEnergy.CostMultiplier(world, catalog, controller.Token.PilotId, StructureWeaponRules.EngineeringSystemsSkill),
            ElectronicCostMultiplier = controller is null
                ? 1
                : StructureEnergy.CostMultiplier(world, catalog, controller.Token.PilotId, StructureWeaponRules.ElectronicSystemsSkill),
            Weapons = controller?.Weapons.Values.Where(cycle => cycle.Active(now)).OrderBy(cycle => cycle.ModuleId).ToArray() ?? [],
            Equipment =
                world is EconomyTransaction
                    ? StructureEquipmentPersistence
                        .Equipment(world, catalog, structure)
                        .Where(item => !item.Profile.Service)
                        .Select(item => new StructureModule(item.ItemId, item.Profile.TypeId, item.FlagId, item.Online, null)
                        {
                            ReadyAt = world.Set<Eden.Data.World.Combat.ModuleCooldown>().Find(item.ItemId)?.ReadyAt ?? 0,
                        })
                        .ToArray()
                    : [],
            Battle = battle,
            DamageFractions = battle?.Health.Fractions(StructureBattlePersistence.Profile(world, catalog, structure).Defense),
            Upkeep = StructureRules.Upkeep(structure.LowPowerAt, modules.Any(m => m.Online), now, structure.TypeId, structure.AbandonAt),
        };
    }

    public IReadOnlyList<StructureSnapshot> List(long pilotId, int? systemId = null) =>
        Execute(
            (world, catalog, _) =>
                world
                    .Filter<SavedStructure>(s => s.State != StructureState.Destroyed && (!systemId.HasValue || s.SystemId == systemId))
                    .OrderBy(s => s.Id)
                    .AsEnumerable()
                    .Select(s => Snapshot(world, catalog, s, Now))
                    .ToArray(),
            systemId
        );

    public StructureSnapshot? Read(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
                world.Set<SavedStructure>().Find(structureId) is { State: not StructureState.Destroyed } s
                    ? Snapshot(world, catalog, s, Now)
                    : null,
            structureId: structureId
        );

    public bool HasService(long pilotId, long structureId, StructureService service) =>
        Execute(
            (world, catalog, now) =>
                world.Set<SavedStructure>().Find(structureId) is { } structure
                && HasService(world, catalog, structure, pilotId, now, service),
            pilotId: pilotId,
            structureId: structureId
        );

    public IReadOnlyList<StructureService> AvailableServices(long pilotId, long structureId) =>
        Execute<IReadOnlyList<StructureService>>(
            (world, catalog, now) =>
            {
                if (world.Set<SavedStructure>().Find(structureId) is not { } structure)
                {
                    return [];
                }
                var services = Snapshot(world, catalog, structure, now).Services;
                return services.Where(service => HasService(world, catalog, structure, pilotId, now, service, services)).ToArray();
            },
            pilotId: pilotId,
            structureId: structureId
        );

    private static bool HasService(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        long pilotId,
        long now,
        StructureService service,
        IReadOnlyList<StructureService>? active = null
    ) =>
        service switch
        {
            StructureService.CynoBeacon => CapitalNavigationStore.CanUseBeacon(world, catalog, structure, pilotId, now),
            StructureService.JumpBridge => PilotJumpBridgeStore.CanUse(world, catalog, structure, pilotId, now),
            StructureService.JumpClone or StructureService.Medical => StructureCloneFees.AvailableCost(world, catalog, structure, pilotId)
                is not null,
            StructureService.Market => UpwellMarketFees.AvailableRate(world, catalog, structure, pilotId) is not null,
            StructureService.Offices => UpwellOfficeFees.AvailableCost(world, catalog, structure, pilotId) is not null,
            StructureService.AutomaticMoonMining => CanAccessMetenox(world, catalog, structure, pilotId),
            _ => ServiceAccess(world, catalog, structure, pilotId)
                && (active ?? Snapshot(world, catalog, structure, now).Services).Contains(service)
                && (
                    UpwellIndustryFeeRules.Kind(service) is null || UpwellIndustryFees.Rate(world, structure, pilotId, service) is not null
                ),
        };

    IReadOnlyList<UpwellCloneFee> IUpwellCloneFees.Read(long pilotId, long profileId) =>
        StructureCloneFees.Read(database, pilotId, profileId);

    void IUpwellCloneFees.Save(long pilotId, long profileId, IReadOnlyList<UpwellCloneFee> fees) =>
        StructureCloneFees.Save(database, pilotId, profileId, fees);

    long? IUpwellCloneFees.Quote(long pilotId, long structureId) =>
        Execute<long?>(
            (world, catalog, _) =>
                world.Set<SavedStructure>().Find(structureId) is { } structure
                    ? StructureCloneFees.AvailableCost(world, catalog, structure, pilotId)
                    : null,
            pilotId: pilotId,
            structureId: structureId
        );

    IReadOnlyDictionary<long, long> IUpwellCloneFees.Quotes(long pilotId, IReadOnlyList<long> structureIds)
    {
        Dictionary<long, long> fees = [];
        if (structureIds.Count == 0)
        {
            return fees;
        }
        long[] ids = structureIds.Distinct().ToArray();
        IEnumerable<int> Systems(WorldAction rows) => ids.Select(id => rows.Structure(id)?.SystemId).OfType<int>().Distinct();
        using CatalogDbContext catalog = new(database.CatalogPath);
        using var scope = new WorldActionScope(database, select: world => new(pilots: [pilotId], systems: Systems(world)));
        var world = scope.World;
        long now = Now;
        foreach (int system in Systems(world))
        {
            Advance(world, catalog, now, system);
        }
        foreach (long id in ids)
        {
            if (
                world.Set<SavedStructure>().Find(id) is { } structure
                && StructureCloneFees.AvailableCost(world, catalog, structure, pilotId) is long fee
            )
            {
                fees.Add(id, fee);
            }
        }
        scope.Commit();
        return fees;
    }

    public IReadOnlyList<StructureLocation> Names(IReadOnlyList<long> structureIds)
    {
        var reads = Eden.World.Runtime.LiveReadModels.Find(database.Path);
        return structureIds
            .Distinct()
            .Select(id => reads is null ? LoadName(id) : reads.StructureName(id, () => LoadName(id)))
            .OfType<StructureLocation>()
            .ToArray();
    }

    private StructureLocation? LoadName(long id)
    {
        return WorldActionScope.Inspect<StructureLocation?>(
            database,
            world =>
                world.Set<SavedStructure>().Find(id) is { State: not StructureState.Destroyed } s
                    ? new(s.Id, s.Name, s.SystemId, new(s.X, s.Y, s.Z))
                    : null
        );
    }

    public IReadOnlyList<InventoryItem> Inventory(long pilotId, long structureId) =>
        Execute(
            (world, catalog, _) =>
            {
                var structure = Require(world, structureId);
                bool gunnerOnly = !HasManagementRole(world, structure, pilotId) && IsAuthorizedGunner(world, catalog, structure, pilotId);
                if (!gunnerOnly)
                {
                    Manage(world, structure, pilotId);
                }
                return world
                    .Filter<OwnedItem>(i =>
                        i.LocationId == structureId
                        && i.OwnerId == structure.CorporationId
                        && i.FlagId != (int)InventoryFlag.AssetSafety
                        && i.FlagId != (int)InventoryFlag.MoonMaterialBay
                    )
                    .Where(i =>
                        !gunnerOnly
                        || i.FlagId == (int)InventoryFlag.FighterBay
                        || i.FlagId == (int)InventoryFlag.Cargo
                        || i.FlagId >= (int)InventoryFlag.LowSlot0 && i.FlagId <= (int)InventoryFlag.HighSlot7
                    )
                    .OrderBy(i => i.Id)
                    .AsEnumerable()
                    .Select(i => PilotInventoryStore.Read(catalog, i))
                    .ToArray();
            },
            pilotId: pilotId,
            structureId: structureId
        );

    public StructureResult Deploy(long pilotId, StructureDeployment deployment) =>
        Mutate(pilotId, null, deployment.ItemId, (world, catalog, now) => Deploy(world, catalog, pilotId, deployment, now));

    internal static StructureSnapshot Deploy(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        StructureDeployment deployment,
        long now
    )
    {
        var pilot = Pilot(world, pilotId);
        var corporation =
            world.Set<SavedCorporation>().Find(pilot.CorporationId)
            ?? throw new InvalidDataException("Only a player corporation may deploy Upwell structures.");
        var authority = CorporationRoleStore.Effective(world, pilotId, corporation).Roles;
        if (!authority.Has(CorporationRole.StationManager))
        {
            throw new InvalidDataException("Structure management authority is required.");
        }
        if (!StructureRules.CorporationIsOldEnough(corporation.CreatedAt, now, world.Settings.Structures))
        {
            int days = world.Settings.Structures.MinimumCorporationAgeDays;
            throw new InvalidDataException($"Minimum corporation age for anchoring is {days} days.");
        }
        var ship = pilot.ActiveShip;
        var position = ship.Position ?? throw new InvalidDataException("Deploy from a ship in space.");
        var item = world.Set<OwnedItem>().Find(deployment.ItemId);
        if (
            item is null
            || item.OwnerId != pilotId
            || item.LocationId != ship.Id
            || !StructureRules.IsDeploymentHold(item.FlagId)
            || item.Quantity < 1
            || item.Singleton
        )
        {
            throw new InvalidDataException("The packaged structure must be in your active ship's cargo, fleet or infrastructure hold.");
        }
        var profile = StructureCatalog.Require(catalog, item.TypeId);
        if (profile.Family is StructureFamily.SovereigntyHub or StructureFamily.Skyhook)
        {
            throw new InvalidDataException("Launch sovereignty hubs and Orbital Skyhooks through their dedicated Deploy action.");
        }
        int system = position.SystemId ?? catalog.RequireStation(ship.StationId).SolarSystemId;
        var restrictions = catalog.Read(CatalogData.Client.Solarsystemcontent, (long)system);
        double security = catalog.Definitions.SystemSecurity.GetValueOrDefault(system);
        if (
            (profile.DisallowHighSecurity || !profile.Dockable) && security >= StructureRules.HighSecurityBoundary
            || restrictions?.DisallowedAnchorCategories?.Contains(StructureRules.CategoryId) == true
            || restrictions?.DisallowedAnchorGroups?.Contains(profile.GroupId) == true
            || catalog.FindSystem(system)?.RegionId == HomeStationRules.PochvenRegion
        )
        {
            throw new InvalidDataException("This structure cannot be deployed in this system.");
        }
        CapitalNavigationStore.CheckPlacement(world, item.TypeId, system, corporation.Id);
        var hostileClaim = HostileClaim(world, system, corporation.Id);
        if (hostileClaim is not null && profile.Size == StructureSize.Medium)
        {
            decimal adm = SovereigntyDevelopmentPersistence.Read(world, system, now).DefenseMultiplier;
            if (StructureRules.BlocksHostileDeployment(item.TypeId, adm))
            {
                throw new InvalidDataException("The claiming alliance's Activity Defense Multiplier blocks this structure deployment.");
            }
        }
        var point = deployment.Position;
        if (
            !double.IsFinite(point.X)
            || !double.IsFinite(point.Y)
            || !double.IsFinite(point.Z)
            || !double.IsFinite(deployment.Yaw)
            || point.DistanceTo(new(position.X, position.Y, position.Z)) > StructureRules.PlacementRange
        )
        {
            throw new InvalidDataException("Choose a finite deployment position within range of your ship.");
        }
        int? moonId = profile.Family is StructureFamily.Refinery or StructureFamily.MoonDrill
            ? MoonMiningRules.FindPoint(point, MoonMiningCatalog.Points(catalog, system))
            : null;
        if (profile.Family == StructureFamily.MoonDrill && moonId is null)
        {
            throw new InvalidDataException("Deploy the Metenox at a moon mining point.");
        }
        if (deployment.MoonId is int requestedMoon && requestedMoon != moonId)
        {
            throw new InvalidDataException("The selected moon does not match the structure's deployment position.");
        }
        if (
            moonId.HasValue
            && world
                .Set<SavedStructure>()
                .Any(s =>
                    s.SystemId == system
                    && s.MoonId == moonId
                    && s.State != StructureState.Destroyed
                    && s.State != StructureState.Unanchored
                )
        )
        {
            throw new InvalidDataException("This moon mining point is already occupied.");
        }
        foreach (var obstacle in SystemObjects.Geometry(catalog, system))
        {
            double separation = StructureRules.DeploymentSeparation(
                profile.GroupId,
                obstacle.GroupId,
                obstacle.CategoryId,
                moonId.HasValue
            );
            if (separation > 0 && point.DistanceTo(obstacle.Position) < obstacle.Radius + profile.Radius + separation)
            {
                throw new InvalidDataException("The deployment position is too close to a celestial, gate or station.");
            }
            if (CelestialWarpPoint.HasFixedWarpInPoint(obstacle))
            {
                double warpSeparation = StructureRules.DeploymentSeparation(
                    profile.GroupId,
                    obstacle.GroupId,
                    obstacle.CategoryId,
                    nearMiningBeacon: false,
                    warpPoint: true
                );
                if (warpSeparation > 0 && point.DistanceTo(CelestialWarpPoint.Resolve(obstacle, point)) < profile.Radius + warpSeparation)
                {
                    throw new InvalidDataException("The deployment position is too close to a celestial warp-in point.");
                }
            }
        }
        if (
            world
                .Filter<SavedStructure>(s => s.SystemId == system && s.State != StructureState.Destroyed)
                .AsEnumerable()
                .Any(s =>
                {
                    var blocker = StructureCatalog.Require(catalog, s.TypeId);
                    double separation = StructureRules.DeploymentSeparation(profile.GroupId, blocker.GroupId, blocker.CategoryId, false);
                    return separation > 0 && point.DistanceTo(new(s.X, s.Y, s.Z)) < separation + profile.Radius + blocker.Radius;
                })
        )
        {
            throw new InvalidDataException("The deployment position is too close to another structure.");
        }
        string name = StructureRules.Name(deployment.Name);
        if (
            deployment.ReinforceWeekday != StructureRules.NoReinforcementWeekday && deployment.ReinforceWeekday is < 0 or > 6
            || deployment.ReinforceHour is < 0 or > 23
        )
        {
            throw new InvalidDataException("Choose a valid reinforcement day and UTC hour.");
        }
        if (deployment.Description.Length > StructureRules.MaximumDescriptionLength)
        {
            throw new InvalidDataException("The structure description is too long.");
        }
        SavedStructure structure = new()
        {
            Id = Math.Max(InventoryPersistence.NextId(world), StructureRules.FirstStructureId + 1),
            TypeId = item.TypeId,
            Name = name,
            Description = deployment.Description,
            CorporationId = corporation.Id,
            SystemId = system,
            MoonId = moonId,
            ReinforceWeekday = deployment.ReinforceWeekday,
            ReinforceHour = deployment.ReinforceHour,
            X = point.X,
            Y = point.Y,
            Z = point.Z,
            Yaw = deployment.Yaw,
            State = profile.Dockable ? StructureState.AnchorVulnerable : StructureState.Anchoring,
            StateEndsAt = checked(
                now + (profile.Dockable ? StructureRules.InitialAnchorRepairDuration : AnchorDuration(world, profile, hostileClaim, now))
            ),
            DeployedAt = now,
            LowPowerAt = now,
            StateStartedAt = now,
            HasCore = profile.BuiltinCoreTypeId.HasValue,
        };
        world.Add(structure);
        StructureAccessProfileStore.DeploymentProfile(world, structure, deployment.AccessProfileId);
        PilotJumpBridgeStore.Place(world, catalog, structure, deployment.DestinationSystemId, now);
        Consume(world, item, 1);
        world.SaveChanges();
        if (profile.BuiltinCoreTypeId is int builtinCore)
        {
            InventoryPersistence.MergeOutput(
                world,
                catalog,
                structure.CorporationId,
                structure.Id,
                StructureRules.CoreRoomFlag,
                builtinCore,
                1
            );
            world.SaveChanges();
        }
        if (profile.BuiltinModuleTypeId is int builtin)
        {
            var module = new OwnedItem
            {
                Id = InventoryPersistence.NextId(world),
                TypeId = builtin,
                OwnerId = corporation.Id,
                LocationId = structure.Id,
                FlagId = StructureRules.FirstServiceSlot,
                Quantity = 1,
                Singleton = true,
            };
            world.Add(module);
            world.Add(
                new SavedStructureService
                {
                    ItemId = module.Id,
                    StructureId = structure.Id,
                    Slot = module.FlagId,
                }
            );
            world.SaveChanges();
        }
        return Snapshot(world, catalog, structure, now);
    }

    private static SavedSovereigntyClaim? HostileClaim(WorldAction world, int system, int corporation) =>
        world.Set<SavedSovereigntyClaim>().Find(system) is { } claim
        && claim.CorporationId != corporation
        && world.Set<SavedAllianceMember>().Find(corporation)?.AllianceId != claim.AllianceId
            ? claim
            : null;

    private static long AnchorDuration(WorldAction world, StructureProfile profile, SavedSovereigntyClaim? claim, long at)
    {
        int index = claim is null ? 0 : SovereigntyRules.StrategicIndex(claim.ClaimedAt, at);
        return StructureRules.Duration(StructureRules.AnchorDuration(profile, index), world.Settings.Structures.AnchoringSpeed);
    }

    private StructureResult Update(
        long pilotId,
        long structureId,
        Action<WorldAction, CatalogDbContext, SavedStructure, Pilot, long> action
    ) =>
        Mutate(
            pilotId,
            structureId,
            null,
            (world, catalog, now) =>
            {
                var structure = Require(world, structureId);
                var pilot = Manage(world, structure, pilotId);
                action(world, catalog, structure, pilot, now);
                world.SaveChanges();
                return Snapshot(world, catalog, structure, now);
            }
        );

    public StructureResult Rename(long pilotId, long structureId, string name) =>
        Update(pilotId, structureId, (_, _, structure, _, _) => structure.Name = StructureRules.Name(name));

    public StructureResult Describe(long pilotId, long structureId, string description) =>
        Update(
            pilotId,
            structureId,
            (_, _, structure, _, _) =>
                structure.Description =
                    description.Length <= StructureRules.MaximumDescriptionLength
                        ? description
                        : throw new InvalidDataException("Description too long.")
        );

    public StructureResult SetAccess(long pilotId, long structureId, bool publicAccess, IReadOnlyList<StructureAccess> members) =>
        Update(
            pilotId,
            structureId,
            (world, _, structure, _, _) =>
            {
                if (members.Any(m => m.MemberId <= 0) || members.DistinctBy(m => m.MemberId).Count() != members.Count)
                {
                    throw new InvalidDataException("Choose distinct positive pilot, corporation, or alliance access identities.");
                }
                structure.PublicAccess = publicAccess;
                var existing = world.Filter<SavedStructureAccess>(a => a.StructureId == structureId).ToDictionary(a => a.MemberId);
                foreach (var member in members)
                {
                    if (existing.Remove(member.MemberId, out var entry))
                    {
                        entry.Allowed = member.Allowed;
                    }
                    else
                    {
                        world.Add(
                            new SavedStructureAccess
                            {
                                StructureId = structureId,
                                MemberId = member.MemberId,
                                Allowed = member.Allowed,
                            }
                        );
                    }
                }
                world.RemoveRange(existing.Values);
            }
        );

    private static OwnedItem AccessibleItem(WorldAction world, Pilot pilot, SavedStructure structure, long itemId)
    {
        var item = world.Set<OwnedItem>().Find(itemId);
        bool docked = pilot.ActiveShip.Position is null && pilot.ActiveShip.StructureId == structure.Id;
        bool nearby =
            pilot.ActiveShip.Position is { SystemId: int system } p
            && system == structure.SystemId
            && new SpacePosition(p.X, p.Y, p.Z).DistanceTo(new(structure.X, structure.Y, structure.Z)) <= StructureCatalogRange;
        if (
            item is null
            || item.OwnerId != pilot.Id
            || item.Quantity <= 0
            || (!docked && !nearby)
            || !(
                item.LocationId == pilot.ActiveShipId && item.FlagId == (int)InventoryFlag.Cargo
                || docked && item.LocationId == structure.Id && item.FlagId == (int)InventoryFlag.Hangar
            )
        )
        {
            throw new InvalidDataException("Use an owned item in your docked hangar or nearby active ship's cargo.");
        }
        return item;
    }

    private const double StructureCatalogRange = 250_000;

    private static void Consume(WorldAction world, OwnedItem item, int quantity)
    {
        if (quantity <= 0 || quantity > item.Quantity)
        {
            throw new InvalidDataException("The requested quantity is unavailable.");
        }
        item.Quantity -= quantity;
        if (item.Quantity == 0)
        {
            world.Remove(item);
        }
    }

    public StructureResult InstallCore(long pilotId, long structureId, long itemId) =>
        Update(pilotId, structureId, (world, catalog, structure, pilot, now) => InstallCore(world, catalog, structure, pilot, itemId, now));

    internal static void InstallCore(
        WorldAction world,
        CatalogDbContext catalog,
        SavedStructure structure,
        Pilot pilot,
        long itemId,
        long now
    )
    {
        var item = AccessibleItem(world, pilot, structure, itemId);
        if (
            structure.HasCore
            || structure.State != StructureState.Onlining
            || StructureCatalog.Require(catalog, structure.TypeId).CoreTypeId != item.TypeId
        )
        {
            throw new InvalidDataException("This structure is not awaiting this quantum core.");
        }
        Consume(world, item, 1);
        InventoryPersistence.MergeOutput(
            world,
            catalog,
            structure.CorporationId,
            structure.Id,
            StructureRules.CoreRoomFlag,
            item.TypeId,
            1
        );
        structure.HasCore = true;
        structure.StateStartedAt = now;
        structure.StateEndsAt = checked(
            now + StructureRules.Duration(StructureRules.RepairDuration, world.Settings.Structures.OnliningSpeed)
        );
    }

    public StructureResult Unanchor(long pilotId, long structureId, bool cancel = false) =>
        Update(
            pilotId,
            structureId,
            (world, catalog, structure, _, now) =>
            {
                CorporationRoleStore.RequireDirector(world, pilotId, CorporationRoleStore.Current(world, pilotId));
                if (cancel)
                {
                    structure.UnanchorAt = null;
                }
                else if (structure.State != StructureState.ShieldVulnerable || structure.UnanchorAt.HasValue)
                {
                    throw new InvalidDataException("The structure cannot begin decommissioning in its current state.");
                }
                else
                {
                    structure.UnanchorAt = checked(
                        now
                        + StructureRules.Duration(
                            StructureRules.UnanchorDuration(StructureCatalog.Require(catalog, structure.TypeId)),
                            world.Settings.Structures.UnanchoringSpeed
                        )
                    );
                }
            }
        );

    public void Advance() => Execute((_, _, _) => true);

    public IReadOnlyList<StaticSpaceObject> Contacts(int systemId)
    {
        if (entosis?.Available == true)
        {
            entosis.Advance(systemId, Now);
        }
        var reads = Eden.World.Runtime.LiveReadModels.Find(database.Path);
        var contacts = (
            reads?.Structures(systemId, database.Catalog.Identity.Generation, Now, () => LoadContacts(systemId)) ?? LoadContacts(systemId)
        ).Contacts;
        var nodes = entosis?.Available == true ? entosis.CommandNodes(systemId) : [];
        return nodes.Count == 0 ? contacts : contacts.Concat(nodes).ToArray();
    }

    private Eden.World.Runtime.StructureContactView LoadContacts(int systemId) =>
        Execute(
            (world, catalog, now) =>
            {
                var structures = world
                    .Filter<SavedStructure>(s => s.SystemId == systemId && s.State != StructureState.Destroyed)
                    .OrderBy(s => s.Id)
                    .ToArray();
                var modules = structures.ToDictionary(
                    s => s.Id,
                    s => world.Filter<SavedStructureService>(module => module.StructureId == s.Id).ToArray()
                );
                var contacts = structures
                    .Select(s =>
                    {
                        var battle = world is EconomyTransaction ? StructureBattlePersistence.Read(world, catalog, s) : null;
                        return new StaticSpaceObject(
                            s.Id,
                            s.TypeId,
                            StructureCatalog.Require(catalog, s.TypeId).GroupId,
                            StructureCatalog.Require(catalog, s.TypeId).CategoryId,
                            s.CorporationId,
                            new(s.X, s.Y, s.Z),
                            (float)StructureCatalog.Require(catalog, s.TypeId).Radius
                        )
                        {
                            Name = s.Name,
                            JumpBridge = PilotJumpBridgeStore.Contact(world, s, now),
                            Collision = StaticCollisionCatalog.Read(catalog, s.TypeId)?.Rotate(s.Yaw),
                            Structure = new(
                                s.State,
                                s.StateStartedAt,
                                s.StateEndsAt,
                                s.UnanchorAt,
                                s.HasCore,
                                StructureRules.Upkeep(s.LowPowerAt, modules[s.Id].Any(module => module.Online), now, s.TypeId, s.AbandonAt)
                            )
                            {
                                Equipment = world
                                    .Filter<OwnedItem>(item => item.LocationId == s.Id && item.OwnerId == s.CorporationId)
                                    .AsEnumerable()
                                    .Where(item => InventoryDefinitions.IsFittedSlot(item.FlagId))
                                    .OrderBy(item => item.FlagId)
                                    .Select(item => new StructureModule(item.Id, item.TypeId, item.FlagId, item.Online, null))
                                    .ToArray(),
                                Yaw = s.Yaw,
                                Battle = battle,
                                Metenox = MetenoxScene(catalog, s, modules[s.Id]),
                                DeploymentTimer =
                                    s.State == StructureState.DeployVulnerable
                                    && s.DeployStartedAt is long start
                                    && s.DeployEndsAt is long end
                                        ? new(start, end)
                                        : null,
                                DamageFractions = battle?.Health.Fractions(StructureBattlePersistence.Profile(world, catalog, s).Defense),
                            },
                            Skyhook =
                                world is EconomyTransaction
                                && s.TypeId == Eden.Gameplay.Sovereignty.SovereigntyResourceRules.SkyhookTypeId
                                && world.Set<Eden.Data.World.Sovereignty.SavedSovereigntySkyhook>().Find(s.Id) is { } skyhook
                                    ? Eden.World.Sovereignty.SovereigntyResourceStore.SkyhookView(world, catalog, skyhook, Now)
                                    : null,
                            Sovereignty =
                                s.TypeId == Eden.Gameplay.Sovereignty.EntosisRules.HubTypeId
                                && Eden.World.Sovereignty.PilotEntosisStore.Snapshot(world, systemId, Now) is { } hub
                                && hub.HubId == s.Id
                                    ? hub
                                    : null,
                        };
                    })
                    .ToArray();
                if (world is EconomyTransaction)
                {
                    contacts = contacts
                        .Concat(
                            structures
                                .Select(s => Eden.World.Sovereignty.SkyhookRaids.Contact(world, catalog, s, now))
                                .OfType<StaticSpaceObject>()
                        )
                        .ToArray();
                }
                long deadline = structures
                    .SelectMany(s => new[] { s.StateEndsAt, s.UnanchorAt, s.DeployEndsAt, s.NextReinforceApply })
                    .Concat(modules.Values.SelectMany(values => values).Where(module => module.Online).Select(module => module.NextFuelAt))
                    .Where(d => d.HasValue && d.Value > now)
                    .Select(d => d!.Value)
                    .DefaultIfEmpty(long.MaxValue)
                    .Min();
                if (world is EconomyTransaction)
                {
                    deadline = Math.Min(
                        deadline,
                        structures
                            .SelectMany(s =>
                            {
                                var battle = world.Set<SavedStructureBattle>().Find(s.Id);
                                return new[]
                                {
                                    battle?.RepairAt,
                                    battle?.PausedUntil,
                                    StructureRules.AbandonmentDeadline(s.TypeId, s.LowPowerAt, s.AbandonAt),
                                };
                            })
                            .Where(at => at > now)
                            .Select(at => at!.Value)
                            .DefaultIfEmpty(long.MaxValue)
                            .Min()
                    );
                }
                var extractions = world.Filter<SavedMoonExtraction>(e => e.SystemId == systemId);
                long? nextFracture = extractions.Where(e => !e.Ended).Select(e => (long?)e.AutoFractureAt).Min();
                long? nextExpiry = extractions.Select(e => e.FieldExpiresAt).Min();
                deadline = Math.Min(deadline, Math.Min(nextFracture ?? long.MaxValue, nextExpiry ?? long.MaxValue));
                if (world is EconomyTransaction)
                {
                    deadline = Math.Min(
                        deadline,
                        world
                            .Filter<Eden.Data.World.Sovereignty.SavedSovereigntySkyhook>(row => row.SystemId == systemId)
                            .AsEnumerable()
                            .SelectMany(row => new[] { row.OnlineAt, Eden.World.Sovereignty.SkyhookRaids.Deadline(row, now) })
                            .Where(at => at > Now)
                            .DefaultIfEmpty(long.MaxValue)
                            .Min()
                    );
                }
                if (starbases?.Enabled == true && world is EconomyTransaction)
                {
                    var towers = StarbaseTowerStore.Contacts(world, catalog, systemId, now);
                    return new Eden.World.Runtime.StructureContactView(
                        Array.AsReadOnly(contacts.Concat(towers.Towers).ToArray()),
                        Math.Min(deadline, towers.Deadline),
                        structures.Any(s => s.UnanchorAt <= now)
                    );
                }
                return new Eden.World.Runtime.StructureContactView(
                    Array.AsReadOnly(contacts),
                    deadline,
                    structures.Any(s => s.UnanchorAt <= now)
                );
            },
            systemId
        );
}
