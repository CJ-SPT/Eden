using Eden.Data.Catalog;
using Eden.Data.World.Flight;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Propulsion;
using Eden.Gameplay.Ships;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Combat.Npcs;
using Eden.World.Fittings;
using Eden.World.Inventory;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Storage;
using Eden.World.Structures;

namespace Eden.World.Flight;

internal sealed partial class PilotCapitalTravelStore
{
    private sealed record MobileCynoProfile(
        int GroupId,
        string Name,
        float Radius,
        int? FieldType,
        long Activation,
        long Lifetime,
        double MaximumSecurity,
        double LaunchRange,
        double GroupSeparation,
        double StationGateSeparation,
        double TowerSeparation,
        double EssSeparation,
        double InhibitionRange,
        long DecloakInterval,
        double DecloakProbability,
        int MaximumPerSystem
    );

    private const int StationGroup = 15;
    private const int StargateGroup = 10;
    private const int ControlTowerGroup = 365;
    private const int LegacyEssGroup = 1273;
    private const int EssGroup = 4079;
    private static readonly CatalogDefinition<MobileCynoProfile> s_mobileProfiles = new("mobile-cyno", LoadMobileProfile);

    public CynoDeployment Deploy(long pilotId, long shipId, IReadOnlyList<long> itemIds, SpacePosition heading, long? ownerId = null)
    {
        if (itemIds.Count is 0 or > 16 || itemIds.Distinct().Count() != itemIds.Count || !double.IsFinite(heading.Length))
        {
            throw new InvalidDataException("Choose distinct items to launch from your active ship.");
        }
        using var world = Live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = ActivePilot(world, pilotId, shipId);
        long now = Now;
        var items = world.Set<OwnedItem>();
        var requested = itemIds
            .Select(id =>
                items.Find(id) is { Quantity: > 0 } item && item.OwnerId == pilotId && item.LocationId == shipId
                    ? item
                    : throw new InvalidDataException("Choose eligible items from your active ship.")
            )
            .ToArray();
        int corporationOwner = 0;
        if (ownerId is long owner && owner != 0 && owner != pilotId)
        {
            if (owner != pilot.CorporationId || requested.Any(item => !InterdictionRules.MobileDisruptor(item.TypeId)))
            {
                throw new InvalidDataException("Choose mobile warp disruptors to deploy for your corporation.");
            }
            corporationOwner = pilot.CorporationId;
        }
        bool hasMobile = requested.Any(item => IsMobileDeployable(item.TypeId));
        if (hasMobile)
        {
            RequireReady(world, catalog, pilot, now, allowSkyhookRaidLink: true);
        }
        else
        {
            world.RequireUncloaked(shipId);
            RequirePostJumpReady(world, shipId, now);
        }
        RequireLiving(world, pilot, PilotFittingStore.ShipAttributes(world, catalog, pilot), now);
        var saved = pilot.ActiveShip.Position!;
        int system = saved.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
        var space = hasMobile ? catalog.Read(CatalogData.Client.Systems, system) : null;
        var origin = new SpacePosition(saved.X, saved.Y, saved.Z);
        var direction = heading.Length > 0 ? heading.Unit : new(1, 0, 0);
        long fleet = hasMobile ? fleets.Identity(pilotId)?.FleetId ?? 0 : 0;
        var existing = hasMobile ? MobileRows(world, system, now).ToList() : [];
        var geometry = hasMobile ? SystemObjects.Geometry(catalog, system) : [];
        Dictionary<long, long> launched = [];
        List<InventoryChange> changes = [];
        bool hasCargoContainers = false;
        if (hasMobile)
        {
            if (space is null)
            {
                throw new InvalidDataException("Deploy in a solar system with known security.");
            }
            world.RemoveRange(
                world
                    .Filter<SavedCynoDeployable>(row => row.ExpiresAt <= now)
                    .AsEnumerable()
                    .Where(row => row.TypeId != AnalysisBeaconRules.TypeId || world.Set<SavedRogueAnalysis>().Find(row.Id) is null)
                    .ToArray()
            );
        }
        foreach (var item in requested)
        {
            if (!IsMobileDeployable(item.TypeId))
            {
                var deployedContainer =
                    CargoContainerDeployment.LaunchFromShip(world, catalog, pilot, item, heading, now)
                    ?? throw new InvalidDataException("Choose a launchable cargo container from your active ship.");
                launched.Add(item.Id, deployedContainer[^1].Item.Id);
                changes.AddRange(deployedContainer);
                hasCargoContainers = true;
                continue;
            }
            if (item.FlagId != (int)InventoryFlag.Cargo)
            {
                throw new InvalidDataException("Choose a supported mobile deployable from your active ship's cargo.");
            }
            bool disruptor = InterdictionRules.MobileDisruptor(item.TypeId);
            var profile = catalog.Definition(s_mobileProfiles, item.TypeId);
            bool analysis = item.TypeId == AnalysisBeaconRules.TypeId;
            if (disruptor)
            {
                CheckDisruptorSystem(system, space?.SecurityStatus);
            }
            if (space?.SecurityStatus is not double security || security > profile.MaximumSecurity)
            {
                throw new InvalidDataException("This deployable requires eligible low-security or null-security space.");
            }
            bool observatory = item.TypeId == MobileObservatoryRules.TypeId;
            if (observatory && (WormholeRules.IsWormholeSystem(system) || AbyssalRules.IsSystem(system)))
            {
                throw new InvalidDataException("A Mobile Observatory cannot deploy in wormhole or Abyssal space.");
            }
            if (observatory && existing.Count(row => row.TypeId == item.TypeId) >= profile.MaximumPerSystem)
            {
                throw new InvalidDataException("The system already has its maximum number of Mobile Observatories.");
            }
            PilotSkillReader.CheckRequirements(world, catalog, pilotId, item.TypeId);
            var point = origin + direction * profile.LaunchRange;
            if (analysis)
            {
                if (!AnalysisEnabled || space.WormholeClassID is not (8 or 9) || security >= StructureRules.HighSecurityBoundary)
                {
                    throw new InvalidDataException("Rogue analysis beacons require a host-enabled low-security or null-security system.");
                }
                _ = catalog.Definition(s_analysisProfile, item.TypeId);
                _ = s_analysisNpcs.Read(catalog, AlvusQueen);
                _ = catalog.RequireItem(RogueDroneInfestationData);
                if (
                    existing.Count(row => row.TypeId == item.TypeId) >= profile.MaximumPerSystem
                    || world
                        .Filter<SavedStructure>(row => row.SystemId == system && row.State != StructureState.Destroyed)
                        .AsEnumerable()
                        .Any(row => point.DistanceTo(new(row.X, row.Y, row.Z)) < UpwellClearance)
                    || world
                        .Filter<SavedStarbaseTower>(row => row.SystemId == system)
                        .AsEnumerable()
                        .Any(row => point.DistanceTo(new(row.X, row.Y, row.Z)) < profile.TowerSeparation)
                )
                {
                    throw new InvalidDataException("Choose a system and position clear of other analysis beacons and structures.");
                }
            }
            if (profile.FieldType is int fieldType)
            {
                RequireCynoSystem(catalog, system);
                if (fleet == 0)
                {
                    throw new InvalidDataException("Join a fleet before deploying a mobile cynosural beacon.");
                }
                if (!CapitalTravelRules.Covert(fieldType))
                {
                    RequireIgnitionUnjammed(world, catalog, system, now);
                    if (Inhibited(world, catalog, system, point, now))
                    {
                        throw new InvalidDataException("Cynosural fields are inhibited at this deployment position.");
                    }
                }
            }
            if (
                existing.Any(row =>
                    (row.TypeId == item.TypeId || profile.FieldType.HasValue && MobileFieldType(row.TypeId).HasValue)
                    && point.DistanceTo(MobilePosition(row)) < profile.GroupSeparation
                )
                || geometry.Any(body => MobileObstructed(profile, point, body, observatory))
                || observatory
                    && world
                        .Filter<SavedStructure>(row => row.SystemId == system && row.State != StructureState.Destroyed)
                        .AsEnumerable()
                        .Any(row => point.DistanceTo(new(row.X, row.Y, row.Z)) < profile.StationGateSeparation)
            )
            {
                throw new InvalidDataException("This position is too close to another object for deployment.");
            }
            var deployed = new SavedCynoDeployable
            {
                Id = world.NextItemId(),
                BeaconId = profile.FieldType.HasValue ? world.NextItemId() : 0,
                PilotId = pilotId,
                FleetId = profile.FieldType.HasValue ? fleet : 0,
                SystemId = system,
                TypeId = item.TypeId,
                OnlineAt = disruptor ? 0 : checked(now + profile.Activation),
                ExpiresAt = checked(now + profile.Lifetime),
                NextDecloakPingAt = observatory ? checked(now + profile.Activation) : 0,
                CorporationOwnerId = corporationOwner,
                X = point.X,
                Y = point.Y,
                Z = point.Z,
            };
            world.Add(deployed);
            existing.Add(deployed);
            launched.Add(item.Id, deployed.Id);
            changes.AddRange(SpendFuel(world, catalog, [item], 1));
        }
        world.Commit();
        return new(launched, changes, hasCargoContainers);
    }

    private static bool IsMobileDeployable(int typeId) =>
        typeId is CapitalTravelRules.MobileInhibitor or MobileObservatoryRules.TypeId or AnalysisBeaconRules.TypeId
        || MobileFieldType(typeId) is not null
        || InterdictionRules.MobileDisruptor(typeId);

    public IReadOnlyList<StaticSpaceObject> Deployables(int systemId)
    {
        long now = Now;
        if (LiveWorld.Find(database.Path) is not { Economy: var economy } || !economy.MayHaveCynos(now))
        {
            return [];
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return economy.Inspect(
            world =>
                MobileRows(world, systemId, now)
                    .AsEnumerable()
                    .Where(row => row.TypeId != AnalysisBeaconRules.TypeId || AnalysisEnabled)
                    .Select(row =>
                    {
                        var profile = catalog.Definition(s_mobileProfiles, row.TypeId);
                        var defense = ShipHealth.DefenseFrom(PilotFittingStore.ReadAttributes(catalog, row.TypeId));
                        var anchoring = InterdictionRules.MobileDisruptor(row.TypeId)
                            ? DisruptorAnchoring(row, profile.Activation, now) with
                            {
                                Mass = catalog.RequireItem(row.TypeId).Mass is > 0 and double mass ? mass : 1,
                            }
                            : null;
                        return new StaticSpaceObject(
                            row.Id,
                            row.TypeId,
                            profile.GroupId,
                            (int)InventoryCategory.Deployable,
                            row.CorporationOwnerId != 0 ? row.CorporationOwnerId : checked((int)row.PilotId),
                            MobilePosition(row),
                            profile.Radius
                        )
                        {
                            IsGlobal = row.TypeId is MobileObservatoryRules.TypeId or AnalysisBeaconRules.TypeId,
                            Solid = anchoring is null,
                            Name = profile.Name,
                            CynoDeployable = new CynoDeployableActivation(
                                anchoring?.Fixed ?? row.OnlineAt <= now,
                                row.OnlineAt,
                                row.ExpiresAt,
                                new(row.Id, defense, MobileHealth(row, defense, now)),
                                row.DamagedAt
                            )
                            {
                                NextDecloakPingAt = row.NextDecloakPingAt,
                                InterdictionAnchoring = anchoring,
                                AnalysisBeacon =
                                    row.TypeId == AnalysisBeaconRules.TypeId
                                        ? AnalysisContact(world, row, profile.Activation, catalog, now)
                                        : null,
                            },
                        };
                    })
                    .ToArray(),
            new(systems: [systemId])
        );
    }

    private static IQueryable<SavedCynoDeployable> MobileRows(WorldAction world, int system, long now) =>
        world.Filter<SavedCynoDeployable>(row => row.SystemId == system && row.ExpiresAt > now);

    internal static SavedCynoDeployable? MobileTarget(WorldAction world, long id, long now) =>
        world.Set<SavedCynoDeployable>().Find(id) is { } row && row.ExpiresAt > now ? row : null;

    internal static SpacePosition MobilePosition(SavedCynoDeployable row) => new(row.X, row.Y, row.Z);

    internal static CombatDamageSettlement DamageMobile(
        WorldAction world,
        SavedCynoDeployable row,
        HullDefense defense,
        DamageVector damage,
        long now
    )
    {
        var result = CombatDamage.Apply(MobileHealth(row, defense, now), defense, damage, row.Id, now);
        var remaining = result.Remaining;
        if (remaining.Destroyed)
        {
            if (row.TypeId == AnalysisBeaconRules.TypeId && world.Set<SavedRogueAnalysis>().Find(row.Id) is not null)
            {
                // Due analysis may already have earned a reward before this hit.
                row.ExpiresAt = now;
            }
            else
            {
                world.Remove(row);
            }
        }
        else if (result.Applied > 0)
        {
            (row.Shield, row.Armor, row.Structure) = (remaining.Shield, remaining.Armor, remaining.Structure);
            row.DamagedAt = now;
        }
        return new(new(row.Id, defense, remaining), result.Applied, remaining.Destroyed, null);
    }

    private static HullDamage MobileHealth(SavedCynoDeployable row, HullDefense defense, long now) =>
        new(
            row.Shield is double shield
                ? ChargedResource.Recharged(
                    shield,
                    defense.Shield,
                    defense.ShieldRechargeMilliseconds,
                    Math.Max(0, (now - row.DamagedAt) / (double)TimeSpan.TicksPerMillisecond)
                )
                : defense.Shield,
            row.Armor ?? defense.Armor,
            row.Structure ?? defense.Structure
        );

    private static bool Inhibited(WorldAction world, CatalogDbContext catalog, int system, SpacePosition position, long now)
    {
        double range = 0;
        foreach (
            var row in MobileRows(world, system, now).Where(row => row.TypeId == CapitalTravelRules.MobileInhibitor && row.OnlineAt <= now)
        )
        {
            range = range > 0 ? range : catalog.Definition(s_mobileProfiles, CapitalTravelRules.MobileInhibitor).InhibitionRange;
            if (position.DistanceTo(MobilePosition(row)) <= range)
            {
                return true;
            }
        }
        return false;
    }

    private static bool MobileObstructed(MobileCynoProfile profile, SpacePosition position, StaticSpaceObject body, bool observatory)
    {
        double clear = body.GroupId switch
        {
            StationGroup or StargateGroup => profile.StationGateSeparation,
            ControlTowerGroup => profile.TowerSeparation,
            LegacyEssGroup or EssGroup => profile.EssSeparation,
            _ => 0,
        };
        double collision = body.Solid ? body.Radius + profile.Radius : 0;
        return position.DistanceTo(body.Position) < (observatory ? Math.Max(clear, collision) : collision + clear);
    }

    private static bool MobileBeaconActive(SavedCynoDeployable row, long now) =>
        row.BeaconId != 0 && row.OnlineAt <= now && row.ExpiresAt > now && MobileFieldType(row.TypeId).HasValue;

    private static int? MobileFieldType(int typeId) =>
        typeId switch
        {
            CapitalTravelRules.MobileBeacon => CapitalTravelRules.MobileField,
            CapitalTravelRules.CovertMobileBeacon => CapitalTravelRules.CovertMobileField,
            _ => null,
        };

    private static CynosuralField MobileBeaconContact(SavedCynoDeployable row)
    {
        int type = MobileFieldType(row.TypeId)!.Value;
        bool covert = CapitalTravelRules.Covert(type);
        return new(
            row.PilotId,
            0,
            0,
            row.FleetId,
            row.SystemId,
            row.OnlineAt,
            row.ExpiresAt,
            new(
                row.BeaconId,
                type,
                covert ? CapitalTravelRules.CovertFieldGroup : CapitalTravelRules.FieldGroup,
                (int)InventoryCategory.Celestial,
                0,
                MobilePosition(row),
                0
            )
            {
                Solid = false,
                IsGlobal = !covert,
                Name = covert ? "Covert Cynosural Field" : "Mobile Cynosural Beacon Field",
            },
            row.Id
        );
    }

    private static MobileCynoProfile LoadMobileProfile(CatalogDbContext catalog, int typeId)
    {
        var type = catalog.FittingType(typeId) ?? throw new InvalidDataException("Missing mobile cynosural deployable type.");
        var fields = catalog.Require(CatalogData.Client.Spacecomponentsbytype, (long)typeId);
        double Read(string component, string key) =>
            fields.GetValueOrDefault(component)?.GetValueOrDefault(key) switch
            {
                ClientSpacecomponentsbytypeValueValueChoiceLong value => value.Value,
                ClientSpacecomponentsbytypeValueValueChoiceDouble value => value.Value,
                _ => 0,
            };
        long Seconds(string component) => (long)(Read(component, "durationSeconds") * TimeSpan.TicksPerSecond);
        if (InterdictionRules.MobileDisruptor(typeId))
        {
            return DisruptorProfile(catalog, type, Seconds("decay"));
        }
        if (Seconds("activate") <= 0 || Seconds("decay") <= Seconds("activate"))
        {
            throw new InvalidDataException("The mobile cynosural deployable has an invalid activation or lifetime.");
        }
        long decloakInterval = checked((long)(Read("decloakEmitter", "interval") * TimeSpan.TicksPerSecond));
        double decloakProbability = Read("decloakEmitter", "decloakProbability");
        int limit = checked((int)Read("deploy", "maxPerSolarSystem"));
        if (typeId == MobileObservatoryRules.TypeId && (decloakInterval <= 0 || decloakProbability is <= 0 or > 1 || limit <= 0))
        {
            throw new InvalidDataException("The Mobile Observatory has invalid decloak parameters.");
        }
        return new(
            type.GroupId,
            type.Name,
            (float)(type.Radius ?? 0),
            MobileFieldType(typeId),
            Seconds("activate"),
            Seconds("decay"),
            Read("deploy", "maxSecurityLevel"),
            Read("deploy", "deployAtRange"),
            Read("deploy", "minDistanceFromOwnGroup"),
            Read("deploy", "minDistanceFromStargatesAndStations"),
            Read("deploy", "minDistanceFromControlTower"),
            Read("deploy", "minDistanceFromESS"),
            Read("cynoInhibitor", "range"),
            decloakInterval,
            decloakProbability,
            limit
        );
    }
}
