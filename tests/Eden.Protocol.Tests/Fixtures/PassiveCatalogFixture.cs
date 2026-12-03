using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Eden.Protocol.Tests.Fixtures;

internal static class PassiveCatalogFixture
{
    private const int OriginalIbisType = 601;

    private sealed record AttributeValue(int Id, double Value);

    private sealed record TypeDefinition(
        int Id,
        string Name,
        int GroupId,
        string GroupName,
        int CategoryId,
        double? Mass,
        double? Radius,
        double? Capacity,
        IReadOnlyList<AttributeValue> Attributes
    );

    private sealed record Record(string Dataset, int Key, JsonElement Data);

    private sealed record SystemDefinition(
        int Id,
        string Name,
        int ConstellationId,
        string ConstellationName,
        int RegionId,
        string RegionName
    );

    private sealed record CelestialDefinition(
        int Id,
        int SolarSystemId,
        int TypeId,
        int GroupId,
        double? Radius,
        int? OrbitId,
        double X,
        double Y,
        double Z
    );

    private sealed record StationDefinition(
        int Id,
        int SolarSystemId,
        int TypeId,
        int OwnerId,
        string OwnerName,
        int OperationId,
        int OrbitId,
        double X,
        double Y,
        double Z
    );

    private sealed record Fixture(
        int Build,
        IReadOnlyList<TypeDefinition> Types,
        IReadOnlyList<Record> Records,
        IReadOnlyList<SystemDefinition>? Systems = null,
        IReadOnlyList<CelestialDefinition>? Celestials = null,
        IReadOnlyList<StationDefinition>? Stations = null
    );

    private static readonly ConcurrentDictionary<string, Lazy<Fixture>> Fixtures = new(StringComparer.Ordinal);

    private static Fixture ReadFixture(string resource)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"Eden.Protocol.Tests.Fixtures.{resource}")!;
        var data = JsonSerializer.Deserialize<Fixture>(stream, JsonSerializerOptions.Web)!;
        Assert.Equal(3662168, data.Build);
        return data;
    }

    // Minimal definitions from the read-only build 3662168 catalog. No world
    // inventory, account, market or resource-cache data is embedded.
    internal static void Load(string path) => Load(path, "PassiveCatalog.json", null);

    internal static void LoadPlanetary(string path) => Load(path, "PlanetaryCatalog.json", null);

    internal static void LoadNpcSupply(string path) => Load(path, "NpcSupplyCatalog.json", null);

    internal static void LoadAbyssal(string path) => Load(path, "AbyssalCatalog.json", null);

    internal static void LoadExpandedMutations(string path) => Load(path, "ExpandedMutationCatalog.json", null);

    internal static void LoadIncursions(string path) => Load(path, "IncursionCatalog.json", null);

    internal static void LoadIncursionSecurity(string path) => Load(path, "IncursionSecurityCatalog.json", null);

    internal static void LoadWormholes(string path) => Load(path, "WormholeCatalog.json", null);

    internal static void LoadPlayerEwar(string path, IReadOnlySet<int>? types = null) => Load(path, "PlayerEwarCatalog.json", types);

    internal static void LoadRemoteRepairs(string path) => Load(path, "RemoteRepairCatalog.json", null);

    internal static void LoadMutadaptiveRemoteRepairs(string path) => Load(path, "MutadaptiveRemoteRepairCatalog.json", null);

    internal static void LoadSignatureSuppression(string path) => Load(path, "SignatureSuppressionCatalog.json", null);

    internal static void LoadTechTwoHulls(string path, int? hull = null) => Load(path, "TechTwoHullCatalog.json", null, hullType: hull);

    internal static void LoadTacticalStances(string path) => Load(path, "TacticalStanceCatalog.json", null);

    internal static void LoadStrategicCruisers(string path) => Load(path, "StrategicCruiserCatalog.json", null);

    internal static void LoadSpatialModules(string path) => Load(path, "SpatialModuleCatalog.json", null);

    internal static void LoadCapitalTravel(string path) => Load(path, "CapitalTravelCatalog.json", null);

    internal static void LoadCapitalPropulsionMutations(string path) => Load(path, "CapitalPropulsionMutations.json", null);

    internal static void LoadAssaultDamageControls(string path) => Load(path, "AssaultDamageControlCatalog.json", null);

    internal static void LoadOverload(string path, IReadOnlySet<int>? types = null) => Load(path, "OverloadCatalog.json", types);

    internal static void LoadAncillaryRemoteRepairs(string path, int? hullType = null) =>
        Load(path, "AncillaryRemoteRepairCatalog.json", null, hullType: hullType);

    internal static void LoadAncillaryRepairs(string path, int? hullType = null) =>
        Load(path, "AncillaryRepairCatalog.json", null, hullType: hullType);

    internal static void LoadRemoteAssistance(string path) => Load(path, "RemoteAssistanceCatalog.json", null);

    internal static void LoadDedAndGhost(string path) => Load(path, "DedAndGhostCatalog.json", null);

    internal static void LoadHacking(string path) => Load(path, "HackingCatalog.json", null);

    internal static void LoadRareExploration(string path) => Load(path, "RareExplorationCatalog.json", null);

    internal static void LoadProbes(string path) => Load(path, "ProbeCatalog.json", null);

    internal static void LoadUtilityDrones(string path) => Load(path, "UtilityDroneCatalog.json", null);

    internal static void LoadMining(string path) => Load(path, "MiningCatalog.json", null);

    internal static void LoadCompression(string path) => Load(path, "CompressionCatalog.json", null);

    internal static void LoadStructures(string path) => Load(path, "StructureCatalog.json", null);

    internal static void LoadInformation(string path, IReadOnlySet<int>? types = null) => Load(path, "InformationCatalog.json", types);

    internal static void LoadCapacitorModules(string path, IReadOnlySet<int>? types = null) =>
        Load(path, "CapacitorModuleCatalog.json", types);

    internal static void LoadInterdiction(string path) => Load(path, "InterdictionCatalog.json", null);

    internal static void LoadSovereignty(string path) => Load(path, "SovereigntyCatalog.json", null);

    internal static void LoadCommandBursts(string path) => Load(path, "CommandBurstCatalog.json", null);

    internal static void LoadSmartbombs(string path, IReadOnlySet<int>? types = null) => Load(path, "SmartbombCatalog.json", types);

    internal static void LoadAreaWeapons(string path) => Load(path, "AreaWeaponCatalog.json", null);

    internal static void LoadAdvancedWeapons(string path) => Load(path, "AdvancedWeaponCatalog.json", null);

    internal static void LoadRigs(string path) => Load(path, "RigCatalog.json", null);

    internal static void LoadImplants(string path, IReadOnlySet<int>? types = null) => Load(path, "ImplantCatalog.json", types);

    internal static void LoadCombatBoosters(string path, IReadOnlySet<int>? types = null) => Load(path, "CombatBoosterCatalog.json", types);

    internal static void LoadStarterProduction(string path) => Load(path, "StarterProductionCatalog.json", null);

    internal static void LoadStarterMarket(string path, IReadOnlySet<int>? types = null) => Load(path, "StarterMarketCatalog.json", types);

    internal static void LoadFrigateHulls(string path) => Load(path, "FrigateHullCatalog.json", null);

    internal static void LoadSmallHulls(string path, IReadOnlySet<int>? types = null) => Load(path, "SmallHullCatalog.json", types);

    internal static void LoadSmallHull(string path, int type) => Load(path, "SmallHullCatalog.json", null, hullType: type);

    internal static void LoadHoldCargo(string path) =>
        Load(
            path,
            "UtilityHullCatalog.json",
            new HashSet<int>
            {
                34,
                1230,
                25268,
                16262,
                16272,
                3645,
                3683,
                3699,
                28668,
                33474,
                2488,
                23055,
                2524,
                25,
                587,
                33513,
                3898,
                16273,
                16275,
                45586,
            }
        );

    internal static void LoadUtilityHulls(string path, IReadOnlySet<int>? types = null) => Load(path, "UtilityHullCatalog.json", types);

    internal static void LoadUtilityHull(string path, int type) => Load(path, "UtilityHullCatalog.json", null, hullType: type);

    internal static void LoadCombatHulls(string path, IReadOnlySet<int>? types = null) => Load(path, "CombatHullCatalog.json", types);

    internal static void LoadCombatDrones(string path) => Load(path, "CombatDroneCatalog.json", null);

    internal static void LoadDroneHulls(string path) => Load(path, "DroneHullCatalog.json", null);

    internal static void LoadDroneHull(string path, int type) => Load(path, "DroneHullCatalog.json", null, hullType: type);

    internal static void LoadDroneEquipment(string path) => Load(path, "DroneEquipmentCatalog.json", null);

    internal static void LoadCombatHull(string path, int type) => Load(path, "CombatHullCatalog.json", null, hullType: type);

    internal static void LoadTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "PassiveTierCatalog.json", types);

    internal static void LoadActiveTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "ActiveTierCatalog.json", types);

    internal static void LoadActiveMetadata(string path, IReadOnlySet<int> types) => Load(path, "ActiveTierCatalog.json", types, false);

    internal static void LoadWeaponTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "HybridTierCatalog.json", types);

    internal static void LoadWeaponMetadata(string path, IReadOnlySet<int> types) => Load(path, "HybridTierCatalog.json", types, false);

    internal static void LoadProjectileTiers(string path, IReadOnlySet<int>? types = null) =>
        Load(path, "ProjectileTierCatalog.json", types);

    internal static void LoadHullRepairTiers(string path, IReadOnlySet<int>? types = null) =>
        Load(path, "HullRepairTierCatalog.json", types);

    internal static void LoadEnergyTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "EnergyTierCatalog.json", types);

    internal static void LoadMissileTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "MissileTierCatalog.json", types);

    internal static void LoadFestivalLaunchers(string path) => Load(path, "FestivalLauncherCatalog.json", null);

    internal static void LoadSupportTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "SupportTierCatalog.json", types);

    internal static void LoadTackleTiers(string path, IReadOnlySet<int>? types = null) => Load(path, "TackleTierCatalog.json", types);

    internal static void LoadNpcPopulation(string path)
    {
        Load(path, "NpcPopulationCatalog.json", null);
        using CatalogDbContext catalog = new(path, writable: true);
        foreach (var source in catalog.Set<SourceRecord>().Where(r => r.Dataset == "sde/npcCorporations").ToArray())
        {
            int id = int.Parse(source.Key, CultureInfo.InvariantCulture);
            string name = source.Read<SdeNpcCorporations>().Name?.En ?? $"NPC {id}";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({id},{name})");
        }
    }

    internal static void LoadCombatAnomalyWorld(string path)
    {
        LoadNpcPopulation(path);
        Load(path, "CombatAnomalyWorldCatalog.json", null);
    }

    internal static void LoadCombatAnomalies(string path) => Load(path, "CombatAnomalyCatalog.json", null);

    internal static void LoadMissions(string path) => Load(path, "MissionCatalog.json", null);

    internal static void LoadCareerMissions(string path) => Load(path, "CareerMissionCatalog.json", null);

    internal static void LoadNpcConvoys(string path) => Load(path, "NpcConvoyCatalog.json", null);

    internal static void LoadNpcMining(string path)
    {
        Load(path, "NpcMiningCatalog.json", null);
        using CatalogDbContext catalog = new(path, writable: true);
        foreach (var source in catalog.Set<SourceRecord>().Where(r => r.Dataset == "sde/npcCorporations").ToArray())
        {
            int id = int.Parse(source.Key, CultureInfo.InvariantCulture);
            string name = source.Read<SdeNpcCorporations>().Name?.En ?? $"NPC {id}";
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({id},{name})");
        }
    }

    private static void Load(string path, string resource, IReadOnlySet<int>? types, bool definitions = true, int? hullType = null)
    {
        var data = Fixtures.GetOrAdd(resource, name => new Lazy<Fixture>(() => ReadFixture(name))).Value;
        if (hullType is int hull)
        {
            // Each lifecycle/bonus case needs its hull, the original Ibis and
            // all fixture equipment/skills. Cohort audits still load every hull.
            types = data
                .Types.Where(t => t.CategoryId != (int)InventoryCategory.Ship || t.Id == hull || t.Id == OriginalIbisType)
                .Select(t => t.Id)
                .ToHashSet();
        }
        using CatalogDbContext catalog = new(path, writable: true);
        using var transaction = catalog.Database.BeginTransaction();
        foreach (var type in data.Types.Where(type => definitions && (types is null || types.Contains(type.Id))))
        {
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemCategory VALUES ({type.CategoryId},{type.CategoryId.ToString()})");
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO ItemGroup VALUES ({type.GroupId},{type.GroupName},{type.CategoryId})");
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO ItemType(Id,Name,GroupId,Mass,Radius,Capacity)
                VALUES ({type.Id},{type.Name},{type.GroupId},{type.Mass},{type.Radius},{type.Capacity})
                """
            );
            foreach (var attribute in type.Attributes)
            {
                catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO DogmaAttribute VALUES ({attribute.Id},{attribute.Id.ToString()})");
                catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO TypeAttribute VALUES ({type.Id},{attribute.Id},{attribute.Value})");
            }
        }
        foreach (var system in data.Systems ?? [])
        {
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO Region VALUES ({system.RegionId},{system.RegionName})");
            catalog.Database.ExecuteSql(
                $"INSERT OR IGNORE INTO Constellation VALUES ({system.ConstellationId},{system.ConstellationName},{system.RegionId})"
            );
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO SolarSystem VALUES ({system.Id},{system.Name},{system.ConstellationId})");
        }
        foreach (var body in data.Celestials ?? [])
        {
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR REPLACE INTO Celestial(Id,SolarSystemId,TypeId,GroupId,Radius,OrbitId,X,Y,Z)
                VALUES ({body.Id},{body.SolarSystemId},{body.TypeId},{body.GroupId},{body.Radius},{body.OrbitId},{body.X},{body.Y},{body.Z})
                """
            );
        }
        foreach (var station in data.Stations ?? [])
        {
            catalog.Database.ExecuteSql($"INSERT OR IGNORE INTO NpcCorporation VALUES ({station.OwnerId},{station.OwnerName})");
            catalog.Database.ExecuteSql(
                $"""
                INSERT OR IGNORE INTO Station(Id,SolarSystemId,TypeId,OwnerId,OperationId,OrbitId,X,Y,Z)
                VALUES ({station.Id},{station.SolarSystemId},{station.TypeId},{station.OwnerId},{station.OperationId},
                        {station.OrbitId},{station.X},{station.Y},{station.Z})
                """
            );
        }
        foreach (var record in data.Records)
        {
            if (types is not null && record.Dataset is "client/types" or "client/typedogma" && !types.Contains(record.Key))
            {
                continue;
            }
            string key = record.Key.ToString(CultureInfo.InvariantCulture);
            if (record.Dataset is "client/blueprints" or "client/dbuffcollections" or "client/fighterabilitiesbytype")
            {
                key = JsonSerializer.Serialize(key);
            }
            string json = record.Data.GetRawText();
            catalog.Database.ExecuteSql($"INSERT OR REPLACE INTO SourceRecord VALUES ({record.Dataset},{key},{json})");
        }
        transaction.Commit();
    }
}
