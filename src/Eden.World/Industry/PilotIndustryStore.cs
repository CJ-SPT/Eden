using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Configuration;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Economy;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Industry;

[Injectable]
internal sealed partial class PilotIndustryStore(
    WorldDatabase database,
    TimeProvider clock,
    IIndustryRandom random,
    IStarbaseTowers? starbases = null
) : IPilotIndustry
{
    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public long FacilityRevision() => Runtime.LiveWorld.Find(database.Path)?.Economy.IndustryFacilityRevision() ?? 0;

    public IReadOnlyDictionary<IndustryActivity, double> MaximumCostIndices() =>
        Runtime.LiveWorld.Find(database.Path)?.Economy.MaximumCostIndices()
        ?? IndustryDefinitions.Activities.ToDictionary(activity => activity, _ => 1d);

    private static Pilot Pilot(WorldAction world, long id) => world.Filter<Pilot>(p => p.Id == id).Single();

    private static IndustryFacility ReadFacility(CatalogDbContext catalog, IndustryStation station) =>
        new(
            station.Id,
            station.TypeId,
            station.OwnerId,
            station.SolarSystemId,
            Manufacturing: HasService(catalog, station),
            Laboratory: HasService(catalog, station, StationService.Laboratory),
            ReactionProducts: ReactionProducts(catalog, station)
        );

    private IndustryFacility PricedFacility(WorldAction world, CatalogDbContext catalog, IndustryStation station, long pilotId)
    {
        bool enabled = EconomicStore.Enabled(world);
        long now = Now;
        var indices = IndustryDefinitions.Activities.ToDictionary(
            activity => activity,
            activity => enabled ? (double)EconomicStore.Index(world, station.SolarSystemId, activity, now) : 0
        );
        Dictionary<StructureService, double>? serviceAccess = null;
        if (station.Assembly is null && station.StructureServices is { } services)
        {
            serviceAccess = [];
            if (
                world.Set<SavedStructure>().Find(station.Id) is { } structure
                && PilotStructureStore.ServiceAccess(world, catalog, structure, pilotId)
            )
            {
                foreach (var service in services)
                {
                    if (
                        service != StructureService.Reprocessing
                        && UpwellIndustryFees.Rate(world, structure, pilotId, service) is decimal rate
                    )
                    {
                        serviceAccess[service] = enabled ? (double)rate : 0;
                    }
                }
            }
        }
        return ReadFacility(catalog, station) with
        {
            Online =
                station.Assembly is not { } array || starbases?.Enabled == true && StarbaseTowerStore.AssemblyOnline(world, array, now),
            CostIndex = indices[IndustryActivity.Manufacturing],
            Tax =
                (station.Assembly is { } local ? (double?)AssemblyTax(local) : null)
                ?? serviceAccess?.GetValueOrDefault(StructureService.BasicManufacturing)
                ?? (enabled ? (double)EconomicRules.NpcFacilityTax : 0),
            ActivityCostIndices = indices,
            ServiceAccess = serviceAccess,
            Modifiers = IndustryFacilityCatalog.Read(catalog, station),
        };
    }

    private static IReadOnlyList<int>? ReactionProducts(CatalogDbContext catalog, IndustryStation station) =>
        station.StructureServices is { } services
        && services.Any(s =>
            s is StructureService.CompositeReactions or StructureService.HybridReactions or StructureService.BiochemicalReactions
        )
            ? ReactionCatalog
                .Recipes(catalog)
                .Values.Where(recipe => services.Contains(recipe.Service))
                .Select(recipe => recipe.Output)
                .Distinct()
                .Order()
                .ToArray()
            : null;

    private static bool HasService(
        CatalogDbContext catalog,
        IndustryStation station,
        StationService service = StationService.Manufacturing
    ) =>
        station.StructureServices is { } services
            ? services.Contains(
                service == StationService.Manufacturing
                    ? Eden.Gameplay.Structures.StructureService.Manufacturing
                    : Eden.Gameplay.Structures.StructureService.Laboratory
            )
            : StationCapabilities.Has(catalog, station.OperationId, service);

    private static IndustryStation Station(
        WorldAction world,
        CatalogDbContext catalog,
        long id,
        StationService? service = StationService.Manufacturing
    )
    {
        if (world.Set<SavedStarbaseAssembly>().Find(id) is { } array)
        {
            return IndustryStation.From(array);
        }
        if (id >= StructureRules.FirstStructureId)
        {
            var structure = PilotStructureStore.Require(world, id);
            var snapshot = PilotStructureStore.Snapshot(world, catalog, structure);
            var location = IndustryStation.From(snapshot);
            if (service.HasValue && !HasService(catalog, location, service.Value))
            {
                throw new InvalidDataException("This structure's required industry service is offline.");
            }
            return location;
        }
        return NpcStation(catalog, id, service);
    }

    private static IndustryStation NpcStation(CatalogDbContext catalog, long id, StationService? service)
    {
        var station = catalog.Definitions.FindStation(id) is { } npc ? IndustryStation.From(npc) : null;
        if (
            station is null
            || (
                service.HasValue
                    ? !HasService(catalog, station, service.Value)
                    : !HasService(catalog, station) && !HasService(catalog, station, StationService.Laboratory)
            )
        )
        {
            throw new InvalidDataException("This station does not provide the requested industry service.");
        }
        return station;
    }

    private static IndustryStation CurrentStation(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        StationService? service = StationService.Manufacturing
    )
    {
        var pilot = Pilot(world, pilotId);
        if (pilot.ActiveShip.Position is not null || pilot.ActiveShip.DockedLocationId != stationId)
        {
            throw new InvalidDataException("Use industry from your current station while docked.");
        }
        if (
            stationId >= StructureRules.FirstStructureId
            && !PilotStructureStore.ServiceAccess(world, catalog, PilotStructureStore.Require(world, stationId), pilotId)
        )
        {
            throw new InvalidDataException("Industry access to this structure is denied.");
        }
        return Station(world, catalog, stationId, service);
    }

    private static int ShipSystem(WorldAction world, CatalogDbContext catalog, Ship ship) =>
        ship.Position?.SystemId
        ?? (ship.StructureId is long structure ? world.StructureSystemId(structure) : catalog.RequireStation(ship.StationId).SolarSystemId);

    private static bool WithinJobRange(CatalogDbContext catalog, int source, int target, int skillLevel) =>
        source == target
        || skillLevel > 0
            && catalog.Definitions.StargateDistance(source, target) is int jumps
            && jumps <= IndustryDefinitions.FacilityJumpRange(skillLevel);

    private IndustryStation JobStation(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long stationId,
        long now,
        IndustryActivity? activity = null
    )
    {
        if (world.Set<SavedStarbaseAssembly>().Find(stationId) is { } array)
        {
            RequireAssembliesEnabled();
            if (activity is not (null or IndustryActivity.Manufacturing))
            {
                throw new InvalidDataException("This assembly array only supports ammunition manufacturing.");
            }
            StarbaseTowerStore.RequireAssemblyIndustry(world, catalog, pilotId, array, now, requireOnline: activity.HasValue);
            return IndustryStation.From(array);
        }
        StationService? service = activity switch
        {
            IndustryActivity.Manufacturing => StationService.Manufacturing,
            IndustryActivity.ResearchMaterial or IndustryActivity.ResearchTime or IndustryActivity.Copying or IndustryActivity.Invention =>
                StationService.Laboratory,
            null or IndustryActivity.Reaction => null,
            _ => throw new InvalidDataException("Choose a recognized industry activity."),
        };
        if (stationId >= StructureRules.FirstStructureId && activity is null or IndustryActivity.Reaction)
        {
            return ReactionStation(world, catalog, pilotId, stationId, now, requireOnlineReactor: true);
        }
        if (world is not EconomyTransaction || stationId >= StructureRules.FirstStructureId || activity == IndustryActivity.Reaction)
        {
            return CurrentStation(world, catalog, pilotId, stationId, service);
        }
        var pilot = Pilot(world, pilotId);
        var ship = pilot.ActiveShip;
        var station = NpcStation(catalog, stationId, service);
        if (ship.Position is null && ship.DockedLocationId == stationId)
        {
            return station;
        }
        int system = ShipSystem(world, catalog, ship);
        if (system != station.SolarSystemId)
        {
            // The pinned Alpha skill lists omit both NPC industry range skills.
            int rangeSkill = 0;
            if (world.Set<Account>().Find(pilot.AccountId)?.GradeAt(now) == AccountCloneGrade.Omega)
            {
                int manufacturing =
                    service == StationService.Manufacturing || service is null && HasService(catalog, station)
                        ? Level(world, catalog, pilotId, (int)IndustrySkill.SupplyChainManagement)
                        : 0;
                int science =
                    service == StationService.Laboratory || service is null && HasService(catalog, station, StationService.Laboratory)
                        ? Level(world, catalog, pilotId, (int)IndustrySkill.ScientificNetworking)
                        : 0;
                rangeSkill = Math.Max(manufacturing, science);
            }
            if (!WithinJobRange(catalog, system, station.SolarSystemId, rangeSkill))
            {
                throw new InvalidDataException(
                    service switch
                    {
                        StationService.Manufacturing => "Your Supply Chain Management skill does not reach this manufacturing facility.",
                        StationService.Laboratory => "Your Scientific Networking skill does not reach this laboratory.",
                        _ => "Your Supply Chain Management or Scientific Networking skill does not reach this facility.",
                    }
                );
            }
        }
        return station;
    }

    public void CheckStation(long pilotId, long stationId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        WorldActionScope.Inspect(database, world => CurrentStation(world, catalog, pilotId, stationId, null));
    }

    public void CheckAccess(long pilotId, long stationId)
    {
        // LobbyWnd checks both service IDs even at factory-only stations.
        // Public NPC stations have no Eden standing restriction; availability
        // of manufacturing itself is checked independently on every job.
        CheckStation(pilotId, stationId);
    }

    public IndustryFacility Facility(long pilotId, long stationId)
    {
        starbases?.AdvanceFuel();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                _ = Pilot(world, pilotId);
                if (world.Set<SavedStarbaseAssembly>().Find(stationId) is { } array && !CanReadAssembly(world, pilotId, array))
                {
                    throw new InvalidDataException("This corporation assembly array is unavailable.");
                }
                return PricedFacility(world, catalog, Station(world, catalog, stationId, null), pilotId);
            }
        );
    }

    public IReadOnlyList<IndustryFacility> Facilities(long pilotId)
    {
        starbases?.AdvanceFuel();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var pilot = Pilot(world, pilotId);
                var ship = pilot.ActiveShip;
                // Browsing depends on the pilot's location, even at a station without industry services.
                int systemId = ShipSystem(world, catalog, ship);
                int regionId = catalog.RequireSystem(systemId).RegionId;
                return catalog
                    .Definitions.Stations.Values.Where(s => catalog.Definitions.Systems[s.SolarSystemId].RegionId == regionId)
                    .OrderBy(s => s.Id)
                    .AsEnumerable()
                    .Select(IndustryStation.From)
                    .Concat(
                        world
                            .Filter<Eden.Data.World.Structures.SavedStructure>(s =>
                                s.State != Eden.Gameplay.Structures.StructureState.Destroyed
                            )
                            .AsEnumerable()
                            .Where(s =>
                                catalog.Definitions.Systems[s.SystemId].RegionId == regionId
                                && PilotStructureStore.ServiceAccess(world, catalog, s, pilotId)
                            )
                            .Select(s => IndustryStation.From(PilotStructureStore.Snapshot(world, catalog, s)))
                    )
                    .Concat(
                        starbases?.Enabled == true
                            ? world
                                .Filter<SavedStarbaseAssembly>(row => row.CorporationId == pilot.CorporationId)
                                .AsEnumerable()
                                .Where(array => catalog.Definitions.Systems[array.SystemId].RegionId == regionId && ArrayIsAnchored(array))
                                .Select(IndustryStation.From)
                            : []
                    )
                    .Where(s =>
                        s.Assembly is not null
                        || HasService(catalog, s)
                        || HasService(catalog, s, StationService.Laboratory)
                        || s.StructureServices?.Contains(Eden.Gameplay.Structures.StructureService.Reactions) == true
                    )
                    .Select(s => PricedFacility(world, catalog, s, pilotId))
                    .ToArray();
            }
        );
    }

    public IReadOnlyList<IndustryFacility> FacilitiesById(long pilotId, IReadOnlyList<long> facilityIds)
    {
        starbases?.AdvanceFuel();
        var live =
            Eden.World.Runtime.LiveWorld.Find(database.Path)
            ?? throw new InvalidOperationException("Industry facility batches require a resident world.");
        using CatalogDbContext catalog = new(database.CatalogPath);
        return live.Economy.Inspect<IReadOnlyList<IndustryFacility>>(world =>
        {
            var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
            List<IndustryFacility> facilities = [];
            foreach (long id in facilityIds.Distinct())
            {
                IndustryStation station;
                if (world.Set<SavedStarbaseAssembly>().Find(id) is { } array)
                {
                    if (!CanReadAssembly(world, pilot.Id, array))
                    {
                        continue;
                    }
                    station = IndustryStation.From(array);
                }
                else if (id >= StructureRules.FirstStructureId)
                {
                    var structure = world.Set<SavedStructure>().Find(id);
                    if (
                        structure is null
                        || structure.State == StructureState.Destroyed
                        || !PilotStructureStore.Access(world, structure, pilotId)
                    )
                    {
                        continue;
                    }
                    station = IndustryStation.From(PilotStructureStore.Snapshot(world, catalog, structure));
                }
                else
                {
                    if (catalog.Definitions.FindStation(id) is not { } npc)
                    {
                        continue;
                    }
                    station = IndustryStation.From(npc);
                }
                // An existing job still needs its structure metadata when its service goes offline.
                if (
                    station.StructureServices is not null
                    || HasService(catalog, station)
                    || HasService(catalog, station, StationService.Laboratory)
                )
                {
                    facilities.Add(PricedFacility(world, catalog, station, pilotId));
                }
            }
            return facilities;
        });
    }

    private static IReadOnlyDictionary<DogmaAttributeId, double> Attributes(CatalogDbContext catalog, int typeId) =>
        catalog.Definitions.Attributes(typeId);

    public IReadOnlyList<int> ScienceProductCategories()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return catalog.Definitions.Items.Values.Select(t => t.CategoryId).Distinct().Order().ToArray();
    }

    public IReadOnlyList<int> ProductTypes(long? stationId = null)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                if (stationId is not long id)
                {
                    return ProductTypes(catalog);
                }
                var station = Station(world, catalog, id, null);
                if (station.Assembly is not null)
                {
                    return [StarbaseAssemblyRules.Product];
                }
                if (!HasService(catalog, station))
                {
                    return [];
                }
                double security = ManufacturingCatalog.Security(catalog, station.SolarSystemId);
                bool supercapital =
                    station.StructureServices?.Contains(StructureService.SupercapitalManufacturing) == true
                    && world.Set<SavedStructure>().Find(id) is { } shipyard
                    && StructureIndustry.SupercapitalConstruction(world, catalog, shipyard);
                return ProductTypes(catalog).Where(t => ManufacturingCatalog.Allowed(catalog, t, security, supercapital)).ToArray();
            }
        );
    }

    internal static IReadOnlyList<int> ProductTypes(CatalogDbContext catalog) =>
        ManufacturingCatalog.Recipes(catalog).Values.Select(r => r.ProductTypeId).Distinct().Order().ToArray();

    private static bool Active(IndustryJob job) => job.Status == IndustryJobStatus.Installed;

    internal static bool Ready(WorldAction world, IndustryJob job, long now) =>
        job.SuspendedAt is null && (job.CapsuleerEndTicks is long due ? world.ActiveTicks >= due : now >= job.EndTime);

    private static long EndTime(WorldAction world, IndustryJob job, long now) =>
        Active(job) && job.CapsuleerEndTicks is long due
            ? Math.Max(job.EndTime, checked(now + (due - (job.CapsuleerSuspendedTicks ?? world.ActiveTicks))))
            : job.EndTime;

    internal static bool IsInstalled(WorldDbContext world, long itemId) => IsInstalled(new SqlWorldAction(world), itemId);

    internal static bool IsInstalled(WorldAction world, long itemId) =>
        world is EconomyTransaction resident
            ? resident.BlueprintInstalled(itemId)
            : world.Filter<IndustryJob>(j => j.BlueprintId == itemId && j.Status == IndustryJobStatus.Installed).Any();

    private static OwnedBlueprint ReadBlueprint(WorldAction world, CatalogDbContext catalog, OwnedItem item)
    {
        var inventory = PilotInventoryStore.Read(catalog, item);
        if (
            inventory.CategoryId is not ((int)InventoryCategory.Blueprint or (int)InventoryCategory.Relic)
                && !ReactionCatalog.Recipes(catalog).ContainsKey(item.TypeId)
            || BlueprintStation(world, catalog, item) is null
        )
        {
            throw new InvalidDataException("Use an owned blueprint or ancient relic in a station Item Hangar.");
        }
        var station = Station(world, catalog, BlueprintStation(world, catalog, item)!.Value, null);
        var facility = ReadFacility(catalog, station);
        bool corporation = CorporationBlueprintStation(world, item) is not null;
        int? containerType = world.Set<OwnedItem>().Find(item.LocationId)?.TypeId;
        bool structureOffice = corporation && containerType is null && station.Id >= StructureRules.FirstStructureId;
        int? locationType =
            containerType
            ?? (
                structureOffice ? station.TypeId
                : corporation ? CorporationStorageRules.OfficeTypeId
                : null
            );
        long? locationId = structureOffice ? station.Id : null;
        int locationFlag = corporation ? CorporationBlueprintFlag(world, item) : (int)InventoryFlag.Hangar;
        long? job = world
            .Filter<IndustryJob>(j => j.BlueprintId == item.Id && j.Status == IndustryJobStatus.Installed)
            .Select(j => (long?)j.Id)
            .SingleOrDefault();
        return inventory.CategoryId == (int)InventoryCategory.Relic
            ? new(
                inventory,
                facility,
                job,
                RunsRemaining: item.Quantity,
                LocationTypeId: locationType,
                LocationFlagId: locationFlag,
                LocationId: locationId
            )
            : new(
                inventory,
                facility,
                job,
                item.MaterialEfficiency,
                item.TimeEfficiency,
                item.BlueprintRuns,
                locationType,
                locationFlag,
                locationId
            );
    }

    public IReadOnlyList<OwnedBlueprint> Blueprints(long pilotId, long? stationId = null, long? ownerId = null)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                long owner = ownerId ?? pilotId;
                var access = owner == pilotId ? null : CorporationAccess(world, pilotId, owner, CorporationBlueprintRoles);
                if (owner != pilotId && !access.HasValue)
                {
                    return [];
                }
                long now = Now;
                var types = catalog
                    .Definitions.Items.Values.Where(t => t.CategoryId is (int)InventoryCategory.Blueprint or (int)InventoryCategory.Relic)
                    .Select(t => t.Id)
                    .Concat(ReactionCatalog.Recipes(catalog).Keys)
                    .ToHashSet();
                return world
                    .Filter<OwnedItem>(i => i.OwnerId == owner)
                    .OrderBy(i => i.Id)
                    .AsEnumerable()
                    .Where(i =>
                        types.Contains(i.TypeId)
                        && (access is not { } corporation || CanReadCorporationBlueprint(world, i, corporation, now))
                        && (
                            BlueprintStation(world, catalog, i) is long location
                            && (!stationId.HasValue || location == stationId)
                            && (
                                catalog.Definitions.FindStation(location) is not null
                                || world.Structure(location) is { State: not StructureState.Destroyed }
                                || world.Set<SavedStarbaseAssembly>().Find(location) is not null
                            )
                        )
                    )
                    .Select(i => ReadBlueprint(world, catalog, i))
                    .ToArray();
            }
        );
    }

    public OwnedBlueprint Blueprint(long pilotId, long itemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                var item = world.Set<OwnedItem>().Find(itemId);
                if (item is null || item.OwnerId != pilotId && !CanReadCorporationBlueprint(world, pilotId, item, Now))
                {
                    throw new InvalidDataException("The blueprint is unavailable or belongs to another owner.");
                }
                return ReadBlueprint(world, catalog, item);
            }
        );
    }

    public IReadOnlyDictionary<int, long> Materials(
        long pilotId,
        long stationId,
        IndustryStorage? input = null,
        IndustryActivity? activity = null
    )
    {
        starbases?.AdvanceFuel();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world =>
            {
                _ = JobStation(world, catalog, pilotId, stationId, Now, activity);
                long owner = input?.OwnerId ?? pilotId;
                var storage =
                    owner == pilotId
                        ? Storage(world, catalog, pilotId, stationId, input)
                        : CorporationStorage(world, catalog, pilotId, stationId, owner, input, Now, requireTake: false);
                if (owner != pilotId && !storage.CanTake)
                {
                    return new Dictionary<int, long>();
                }
                return world
                    .Filter<OwnedItem>(i => i.OwnerId == owner && i.LocationId == storage.Id && !i.Singleton)
                    .AsEnumerable()
                    .Where(i => InStorage(i, storage))
                    .GroupBy(i => i.TypeId)
                    .ToDictionary(g => g.Key, g => g.Sum(i => (long)i.Quantity));
            }
        );
    }

    private static int Level(WorldAction world, CatalogDbContext catalog, long pilotId, int typeId) =>
        PilotSkillReader.Level(world, catalog, pilotId, typeId);

    private static IndustryCharacterBonus[] Bonuses(WorldAction world, CatalogDbContext catalog, long pilotId)
    {
        List<IndustryCharacterBonus> result = [];
        foreach (
            var (skill, source, target, additive) in new[]
            {
                (IndustrySkill.Industry, DogmaAttributeId.ManufacturingTimeBonus, DogmaAttributeId.ManufactureTimeMultiplier, false),
                (IndustrySkill.Science, DogmaAttributeId.CopySpeedBonus, DogmaAttributeId.CopySpeedPercent, false),
                (
                    IndustrySkill.Research,
                    DogmaAttributeId.BlueprintManufactureTimeBonus,
                    DogmaAttributeId.ManufacturingTimeResearchSpeed,
                    false
                ),
                (IndustrySkill.Metallurgy, DogmaAttributeId.MineralNeedResearchBonus, DogmaAttributeId.MineralNeedResearchSpeed, false),
                (IndustrySkill.LaboratoryOperation, DogmaAttributeId.LaboratorySlotsBonus, DogmaAttributeId.MaximumLaboratorySlots, true),
                (
                    IndustrySkill.AdvancedLaboratoryOperation,
                    DogmaAttributeId.LaboratorySlotsBonus,
                    DogmaAttributeId.MaximumLaboratorySlots,
                    true
                ),
                (IndustrySkill.AdvancedIndustry, DogmaAttributeId.AdvancedIndustryTimeBonus, DogmaAttributeId.CopySpeedPercent, false),
                (
                    IndustrySkill.AdvancedIndustry,
                    DogmaAttributeId.AdvancedIndustryTimeBonus,
                    DogmaAttributeId.ManufacturingTimeResearchSpeed,
                    false
                ),
                (
                    IndustrySkill.AdvancedIndustry,
                    DogmaAttributeId.AdvancedIndustryTimeBonus,
                    DogmaAttributeId.MineralNeedResearchSpeed,
                    false
                ),
                (
                    IndustrySkill.AdvancedIndustry,
                    DogmaAttributeId.AdvancedIndustryTimeBonus,
                    DogmaAttributeId.InventionResearchSpeed,
                    false
                ),
                (
                    IndustrySkill.AdvancedIndustry,
                    DogmaAttributeId.AdvancedIndustryTimeBonus,
                    DogmaAttributeId.ManufactureTimeMultiplier,
                    false
                ),
                (IndustrySkill.MassProduction, DogmaAttributeId.ManufacturingSlotBonus, DogmaAttributeId.ManufactureSlotLimit, true),
                (
                    IndustrySkill.AdvancedMassProduction,
                    DogmaAttributeId.ManufacturingSlotBonus,
                    DogmaAttributeId.ManufactureSlotLimit,
                    true
                ),
                (IndustrySkill.Reactions, DogmaAttributeId.ReactionTimePerLevel, DogmaAttributeId.ReactionTimeMultiplier, false),
                (IndustrySkill.MassReactions, DogmaAttributeId.ReactionSlotLimit, DogmaAttributeId.ReactionSlotLimit, true),
                (IndustrySkill.AdvancedMassReactions, DogmaAttributeId.ReactionSlotLimit, DogmaAttributeId.ReactionSlotLimit, true),
            }
        )
        {
            int level = PilotSkillReader.Level(world, catalog, pilotId, (int)skill);
            double value = Attributes(catalog, (int)skill).GetValueOrDefault(source) * level;
            if (!double.IsFinite(value))
            {
                throw new InvalidDataException("Invalid industry skill bonus.");
            }
            if (value != 0)
            {
                result.Add(new((int)skill, target, value, additive));
            }
        }
        result.AddRange(WorldTuningRules.IndustryBonuses(world.Settings.Industry));
        return result.ToArray();
    }

    private static IndustryCharacterBonus[] JobBonuses(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        DogmaAttributeId attribute,
        long now
    ) =>
        [
            .. Bonuses(world, catalog, pilotId),
            .. AugmentationModifiers
                .PercentModifiers(world, catalog, pilotId, attribute, now)
                .Select(value => new IndustryCharacterBonus(null, attribute, value, false)),
        ];

    public IReadOnlyList<IndustryCharacterBonus> CharacterBonuses(long pilotId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(database, world => Bonuses(world, catalog, pilotId));
    }

    private IndustryJobDetails ReadJob(WorldAction world, CatalogDbContext catalog, IndustryJob job) =>
        new(
            job.Id,
            job.PilotId,
            job.BlueprintId,
            job.BlueprintTypeId,
            ReadFacility(catalog, Station(world, catalog, job.StationId, null)),
            job.ProductTypeId,
            job.Runs,
            job.OutputQuantity,
            job.StartTime,
            EndTime(world, job, Now),
            job.DurationSeconds,
            !Active(job) ? job.Status
                : job.SuspendedAt.HasValue ? IndustryJobStatus.Paused
                : Ready(world, job, Now) ? IndustryJobStatus.Ready
                : job.Status,
            job.CompletedAt,
            job.CostCents,
            job.Activity,
            job.LicensedRuns,
            job.BlueprintCopy,
            job.Probability,
            job.Status == IndustryJobStatus.Delivered ? job.SuccessfulRuns ?? job.Runs : null,
            job.OptionalTypeId,
            Active(job) ? job.SuspendedAt : null,
            job.OutputLocationId,
            job.OutputFlagId,
            job.BlueprintLocationId ?? world.Set<OwnedItem>().Find(job.BlueprintId)?.LocationId,
            job.BlueprintLocationFlagId ?? (int)InventoryFlag.Hangar,
            job.CorporationId,
            job.CompletedBy
        )
        {
            OutputLocationFlagId = OutputContainerFlag(world, job),
        };

    public IReadOnlyList<IndustryJobDetails> Jobs(long pilotId, bool includeCompleted, long? ownerId = null)
    {
        starbases?.AdvanceFuel();
        long owner = ownerId ?? pilotId;
        using var scope = new WorldActionScope(
            database,
            select: world =>
                new(
                    pilots: [pilotId],
                    systems: OwnerJobs(world, pilotId, owner, includeCompleted)
                        .AsEnumerable()
                        .Select(job => world.Structure(job.StationId)?.SystemId)
                        .OfType<int>()
                )
        );
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var jobs = OwnerJobs(world, pilotId, owner, includeCompleted).OrderByDescending(j => j.Id).ToArray();
        foreach (int system in jobs.Select(job => world.Structure(job.StationId)?.SystemId).OfType<int>().Distinct())
        {
            PilotStructureStore.Advance(world, catalog, Now, system);
        }
        var result = jobs.Select(job => ReadJob(world, catalog, job)).ToArray();
        scope.Commit();
        return result;
    }

    public IndustryJobDetails Job(long pilotId, long jobId)
    {
        starbases?.AdvanceFuel();
        using var scope = new WorldActionScope(
            database,
            select: world =>
                new(
                    pilots: [pilotId],
                    systems: world.Structure(OwnedJob(world, pilotId, jobId).StationId) is { } structure ? [structure.SystemId] : []
                )
        );
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var job = OwnedJob(world, pilotId, jobId);
        AdvanceFacility(world, catalog, job.StationId, Now);
        var result = ReadJob(world, catalog, job);
        scope.Commit();
        return result;
    }

    private static IEnumerable<IndustryJob> OwnerJobs(WorldAction world, long pilotId, long ownerId, bool includeCompleted)
    {
        if (ownerId == pilotId)
        {
            return world.Filter<IndustryJob>(j =>
                j.PilotId == pilotId && j.CorporationId == null && (includeCompleted || j.Status == IndustryJobStatus.Installed)
            );
        }
        return IndustryCorporation(world, pilotId, ownerId) is { } corporation
            ? world.Filter<IndustryJob>(j =>
                j.CorporationId == corporation.Id && (includeCompleted || j.Status == IndustryJobStatus.Installed)
            )
            : [];
    }

    public IReadOnlyDictionary<IndustryActivity, int> JobCounts(long pilotId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var counts = world
                    .Filter<IndustryJob>(j => j.PilotId == pilotId && j.Status == IndustryJobStatus.Installed)
                    .AsEnumerable()
                    .GroupBy(j => j.Activity)
                    .ToDictionary(group => group.Key, group => group.Count());
                return IndustryDefinitions.Activities.ToDictionary(activity => activity, activity => counts.GetValueOrDefault(activity));
            }
        );

    private static void AdvanceFacility(WorldAction world, CatalogDbContext catalog, long stationId, long now)
    {
        if (world.Structure(stationId) is { } structure)
        {
            PilotStructureStore.Advance(world, catalog, now, structure.SystemId);
        }
    }

    private static IndustryJob OwnedJob(WorldAction world, long pilotId, long jobId)
    {
        var job = world.Set<IndustryJob>().Find(jobId);
        return
            job is not null
            && (
                job.CorporationId is int corporateOwner
                    ? IndustryCorporation(world, pilotId, corporateOwner) is not null
                    : job.PilotId == pilotId
            )
            ? job
            : throw new InvalidDataException("The industry job is unavailable to your pilot.");
    }

    public IndustryResult Install(long pilotId, IndustryRequest request)
    {
        starbases?.AdvanceFuel();
        if (request.Activity == IndustryActivity.Reaction)
        {
            return InstallReaction(pilotId, request);
        }
        if (request.Activity != IndustryActivity.Manufacturing)
        {
            return InstallScience(pilotId, request);
        }
        if (request.LicensedRuns != 0)
        {
            throw new InvalidDataException("Manufacturing does not accept licensed copy runs.");
        }
        using var scope = new WorldActionScope(database, new(pilots: [pilotId]));
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = InstallManufacturing(world, catalog, pilotId, request);
        scope.Commit();
        return result;
    }

    internal IndustryResult InstallManufacturing(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        IndustryRequest request,
        int? supplyCorporation = null,
        bool stockOperatorHangar = false,
        bool serverQuote = false
    )
    {
        long now = Now;
        AdvanceFacility(world, catalog, request.FacilityId, now);
        var account = CheckCorporationAccount(world, pilotId, request.FacilityId, request);
        long ownerId = account?.CorporationId ?? pilotId;
        var station = supplyCorporation.HasValue
            ? CurrentStation(world, catalog, pilotId, request.FacilityId)
            : JobStation(world, catalog, pilotId, request.FacilityId, now, IndustryActivity.Manufacturing);
        if (
            station.Assembly is { } array
            && (account?.CorporationId != array.CorporationId || request.BlueprintTypeId != StarbaseAssemblyRules.Blueprint)
        )
        {
            throw new InvalidDataException("Only corporation-owned Antimatter Charge S jobs are supported at this assembly array.");
        }
        var item =
            world.Filter<OwnedItem>(i => i.Id == request.BlueprintId && i.OwnerId == ownerId).SingleOrDefault()
            ?? throw new InvalidDataException("The blueprint is unavailable or belongs to another owner.");
        CheckBlueprintContainer(world, catalog, pilotId, item, request, now);
        var blueprint = ReadBlueprint(world, catalog, item);
        if (
            blueprint.JobId.HasValue
            || blueprint.Facility.Id != request.FacilityId
            || item.TypeId != request.BlueprintTypeId
            || request.Runs <= 0
        )
        {
            throw new InvalidDataException("Choose an available blueprint and positive run count at this station.");
        }
        var recipe =
            ManufacturingCatalog.Recipes(catalog).GetValueOrDefault(item.TypeId)
            ?? throw new InvalidDataException("This blueprint has no valid published manufacturing recipe.");
        if (station.Assembly is not null && recipe.ProductTypeId != StarbaseAssemblyRules.Product)
        {
            throw new InvalidDataException("The mounted ammunition blueprint points to an unsupported product.");
        }
        if (station.Assembly is null)
        {
            StructureIndustry.RequireService(world, catalog, pilotId, request.FacilityId, request.Activity, recipe.ProductTypeId);
        }
        var product = catalog.Definitions.Items[recipe.ProductTypeId];
        var service = StructureIndustryRules.Required(request.Activity, product.CategoryId, product.GroupId);
        decimal facilityTax = FacilityTax(world, station, pilotId, service);
        if (
            request.ProductTypeId.HasValue && request.ProductTypeId != recipe.ProductTypeId
            || !ManufacturingCatalog.Allowed(
                catalog,
                recipe.ProductTypeId,
                ManufacturingCatalog.Security(catalog, station.SolarSystemId),
                station.StructureServices?.Contains(StructureService.SupercapitalManufacturing) == true
            )
        )
        {
            throw new InvalidDataException("This product cannot be manufactured at this station.");
        }
        foreach (var skill in recipe.Skills)
        {
            if (Level(world, catalog, pilotId, skill.TypeId) < skill.Level)
            {
                throw new InvalidDataException("Train the blueprint's required manufacturing skills first.");
            }
        }
        var multipliers = IndustryFacilityCatalog.ForProduct(catalog, station, IndustryActivity.Manufacturing, recipe.ProductTypeId);
        ManufacturingInputs inputs = new(
            recipe.Seconds,
            world
                .Filter<IndustryJob>(j =>
                    j.PilotId == pilotId && j.Status == IndustryJobStatus.Installed && j.Activity == IndustryActivity.Manufacturing
                )
                .Count(),
            JobBonuses(world, catalog, pilotId, DogmaAttributeId.ManufactureTimeMultiplier, now),
            recipe
                .Skills.Select(skill => new ManufacturingSkillTimeBonus(
                    Attributes(catalog, skill.TypeId).GetValueOrDefault(DogmaAttributeId.ManufactureTimePerLevel),
                    Level(world, catalog, pilotId, skill.TypeId)
                ))
                .ToArray(),
            recipe.Materials,
            new(item.MaterialEfficiency, item.TimeEfficiency, item.BlueprintRuns),
            multipliers.Time,
            multipliers.Material
        );
        var calculation =
            supplyCorporation.HasValue || serverQuote
                ? ManufacturingRules.Plan(request.Runs, inputs)
                : ManufacturingRules.Plan(request, inputs);
        long duration = calculation.DurationSeconds;
        var materials = calculation.Materials;
        List<InventoryChange> changes = [];
        ConsumeMaterials(world, catalog, ownerId, JobStorage(world, catalog, pilotId, request, now), materials, changes);
        item = ReserveBlueprint(world, catalog, item, changes);
        var job = world
            .Set<IndustryJob>()
            .Add(
                new()
                {
                    PilotId = pilotId,
                    BlueprintCopy = blueprint.RunsRemaining >= 0,
                    BlueprintId = item.Id,
                    BlueprintTypeId = item.TypeId,
                    StationId = request.FacilityId,
                    ProductTypeId = recipe.ProductTypeId,
                    Runs = request.Runs,
                    OutputQuantity = checked(recipe.OutputQuantity * request.Runs),
                    StartTime = now,
                    EndTime = checked(now + duration * TimeSpan.TicksPerSecond),
                    DurationSeconds = duration,
                    Status = IndustryJobStatus.Installed,
                    MaterialsJson = JsonSerializer.Serialize(materials),
                }
            )
            .Entity;
        SetJobOutput(world, catalog, job, request, item, now);
        if (supplyCorporation is int owner)
        {
            // Group internal component jobs with their sponsoring factory while keeping the output in the operator's hangar.
            job.OutputCorporationId = owner;
            if (!stockOperatorHangar)
            {
                job.OutputFlagId = CorporationStorageRules.MarketDeliveriesFlag;
            }
        }
        double? security = catalog.Definitions.Find(CatalogData.Client.Systems, (long)station.SolarSystemId)?.SecurityStatus;
        if (EconomicStore.Enabled(world) && security is null)
        {
            throw new InvalidDataException("Missing catalog industry security classification.");
        }
        var baseMaterials = IndustryMaterials.Calculate(recipe.Materials, request.Runs);
        var charge = EconomicStore.Manufacturing(
            world,
            pilotId,
            station.SolarSystemId,
            baseMaterials,
            now,
            security ?? 0,
            multipliers.Cost,
            facilityTax
        );
        if (request.QuotedCharge is { } quoted && (quoted.CostCents != charge.CostCents || quoted.TaxCents != charge.TaxCents))
        {
            throw new InvalidDataException("Manufacturing price changed; reopen the blueprint to refresh the quote.");
        }
        job.CostCents = charge.TotalCents;
        world.SaveChanges();
        long? balance = PayCharge(world, pilotId, station, job, charge, account, supplyCorporation, now);
        PilotTaskTrackingStore.Record(world, catalog, pilotId, now, TaskEvents.IndustryStarted);
        RecordManufacturing(
            world,
            catalog,
            job,
            station.SolarSystemId,
            ProjectContributionKind.InstallManufacturingJob,
            job.OutputQuantity,
            now
        );
        return new(ReadJob(world, catalog, job), changes, balance, account);
    }

    public IndustryResult Deliver(long pilotId, long jobId, int systemId) => Finish(pilotId, jobId, systemId, cancel: false);

    public IndustryResult Cancel(long pilotId, long jobId, int systemId) => Finish(pilotId, jobId, systemId, cancel: true);

    private IndustryResult Finish(long pilotId, long jobId, int systemId, bool cancel)
    {
        starbases?.AdvanceFuel();
        using var scope = new WorldActionScope(
            database,
            select: world =>
                new(
                    pilots: [pilotId],
                    systems: world.Structure(OwnedJob(world, pilotId, jobId).StationId) is { } structure ? [structure.SystemId] : []
                )
        );
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var result = Finish(world, catalog, pilotId, jobId, systemId, cancel);
        scope.Commit();
        return result;
    }

    public IReadOnlyList<IndustryResult> DeliverMany(long pilotId, IReadOnlyList<IndustryDelivery> deliveries)
    {
        IndustryDeliveryRules.Validate(deliveries);
        if (deliveries.Count == 0)
        {
            return Array.Empty<IndustryResult>();
        }
        starbases?.AdvanceFuel();
        using var scope = new WorldActionScope(
            database,
            select: world =>
                new(
                    pilots: [pilotId],
                    systems: deliveries
                        .Select(delivery => world.Structure(OwnedJob(world, pilotId, delivery.JobId).StationId)?.SystemId)
                        .OfType<int>()
                )
        );
        var world = scope.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        List<IndustryResult> results = [];
        foreach (var delivery in deliveries)
        {
            results.Add(Finish(world, catalog, pilotId, delivery.JobId, delivery.SystemId, cancel: false));
        }
        scope.Commit();
        return results.AsReadOnly();
    }

    internal IndustryResult Finish(WorldAction world, CatalogDbContext catalog, long pilotId, long jobId, int systemId, bool cancel)
    {
        var job = OwnedJob(world, pilotId, jobId);
        long now = Now;
        AdvanceFacility(world, catalog, job.StationId, now);
        var status = cancel ? IndustryJobStatus.Cancelled : IndustryJobStatus.Delivered;
        var assembly = world.Set<SavedStarbaseAssembly>().Find(job.StationId);
        if (assembly is not null && job.Status == status && assembly.SystemId == systemId)
        {
            return new(ReadJob(world, catalog, job), []);
        }
        var station =
            assembly is { } array ? AssemblyFinishStation(world, catalog, pilotId, array, now)
            : job.Activity == IndustryActivity.Reaction && job.OutputCorporationId is null
                ? ReactionStation(world, catalog, pilotId, job.StationId, now, requireOnlineReactor: false)
            : world is EconomyTransaction && job.StationId < StructureRules.FirstStructureId ? NpcStation(catalog, job.StationId, null)
            : CurrentStation(world, catalog, pilotId, job.StationId, null);
        if (station.SolarSystemId != systemId)
        {
            throw new InvalidDataException("The job belongs to a different solar system.");
        }
        if (job.Status == status)
        {
            return new(ReadJob(world, catalog, job), []);
        }
        if (!Active(job) || !cancel && !Ready(world, job, now))
        {
            throw new InvalidDataException("This industry job cannot be completed yet.");
        }
        List<InventoryChange> changes = [];
        if (!cancel)
        {
            CheckOutputCapacity(world, catalog, job, now);
        }
        if (!cancel && job.Activity is not (IndustryActivity.Manufacturing or IndustryActivity.Reaction))
        {
            DeliverScience(world, catalog, job, changes);
        }
        else if (!cancel)
        {
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    job.CorporationId
                        ?? (job.OutputFlagId == CorporationStorageRules.MarketDeliveriesFlag ? job.OutputCorporationId : null)
                        ?? job.PilotId,
                    job.OutputLocationId ?? job.StationId,
                    job.OutputFlagId,
                    job.ProductTypeId,
                    job.OutputQuantity
                )
            );
        }
        var source = world.Set<OwnedItem>().Find(job.BlueprintId);
        bool relic = catalog.Definitions.Items[job.BlueprintTypeId].CategoryId == (int)InventoryCategory.Relic;
        if (relic)
        {
            if (source is null || source.Quantity < job.Runs)
            {
                throw new InvalidDataException("The installed relic stack no longer has its reserved units.");
            }
            var before = PilotInventoryStore.Read(catalog, source);
            source.Quantity -= job.Runs;
            changes.Add(new(before with { Quantity = source.Quantity }, before));
            if (source.Quantity == 0)
            {
                world.Remove(source);
            }
        }
        else if (job.BlueprintCopy)
        {
            if (source is null || source.BlueprintRuns < job.Runs)
            {
                throw new InvalidDataException("The installed copy no longer has its reserved runs.");
            }
            source.BlueprintRuns -= job.Runs;
            if (source.BlueprintRuns == 0)
            {
                var before = PilotInventoryStore.Read(catalog, source);
                changes.Add(new(before with { Quantity = 0 }, before));
                world.Remove(source);
            }
        }
        // Cancellation releases the blueprint and slot, but consumes the paid
        // materials. A completed job delivers once, even after reconnect/retry.
        if (!cancel)
        {
            job.EndTime = EndTime(world, job, now);
        }
        job.Status = status;
        job.CompletedAt = now;
        job.CompletedBy = pilotId;
        job.SuspendedAt = null;
        job.CapsuleerSuspendedTicks = null;
        if (!cancel && job.Activity == IndustryActivity.Manufacturing)
        {
            MarketProgressionStore.Claim(world, catalog, job);
            PilotTaskTrackingStore.Record(world, catalog, pilotId, job.CompletedAt.Value, TaskEvents.IndustryDelivered);
            if (job.CorporationId is null && job.PilotId == pilotId)
            {
                HostedOperationsStore.Record(
                    world,
                    catalog,
                    pilotId,
                    HostedOperationEvent.Manufacture,
                    job.ProductTypeId,
                    job.OutputQuantity
                );
            }
            RecordManufacturing(world, catalog, job, systemId, ProjectContributionKind.CompleteManufacturingJob, 1, now);
            RecordManufacturing(world, catalog, job, systemId, ProjectContributionKind.ManufactureItem, job.OutputQuantity, now);
        }
        world.SaveChanges();
        return new(ReadJob(world, catalog, job), changes);
    }

    private static void RecordManufacturing(
        WorldAction world,
        CatalogDbContext catalog,
        IndustryJob job,
        int systemId,
        ProjectContributionKind kind,
        int quantity,
        long now
    )
    {
        int corporation = job.CorporationId ?? world.Pilots.Find(job.PilotId)?.CorporationId ?? 0;
        long office =
            corporation >= CorporationRules.FirstCorporationId ? IndustryOffice(world, corporation, job.StationId, now)?.Id ?? 0 : 0;
        ProjectContributions.Record(
            world,
            catalog,
            new(
                kind,
                job.PilotId,
                quantity,
                TypeId: job.ProductTypeId,
                SolarSystemId: systemId,
                LocationId: job.StationId,
                TargetId: job.Id,
                TargetCorporationId: job.CorporationId ?? 0,
                OfficeId: office,
                OnBehalfOfCorporation: job.CorporationId is not null,
                BlueprintTypeId: job.BlueprintTypeId
            ),
            now
        );
    }
}
