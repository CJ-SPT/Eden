using Eden.Data.World.Inventory;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Inventory;

[Injectable]
internal sealed partial class CargoContainerStore(WorldDatabase database, TimeProvider clock, IPilotCombatPresence? presence = null)
    : ICargoContainers,
        IDeployedCargoContainers
{
    private LiveWorld Live => LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Containers require a resident world.");

    public bool Handles(long itemId) =>
        LiveWorld.Find(database.Path) is { } live
        && live.Economy.Inspect(world =>
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            return world.Set<OwnedItem>().Find(itemId) is { } item
                && Eden.World.Structures.AssetSafetyStore.Ancestor(world, itemId) is null
                && CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, item));
        });

    public CargoContainerContents Read(
        long pilotId,
        long itemId,
        CargoContainerAccess access,
        bool includeContents = true,
        bool renewAnchoring = false
    )
    {
        if (!includeContents || !renewAnchoring || !HandlesDeployed(itemId))
        {
            return Inspect(pilotId, itemId, ReadInventory);
        }

        using var action = Live.Economy.Begin(new(pilots: [pilotId], resources: [new(SharedSimulationResource.Wreck, itemId)]));
        using CatalogDbContext definitions = new(database.CatalogPath);
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        var container = Require(action, definitions, pilotId, itemId, deployedAt: now);
        var contents = ReadInventory(action, definitions, container);
        RefreshAnchorLifetime(action.Set<SavedDeployedCargoContainer>().Find(itemId), now);
        action.Commit();
        return contents;

        CargoContainerContents ReadInventory(WorldAction world, CatalogDbContext catalog, OwnedItem item)
        {
            if (includeContents)
            {
                RequireContentsAccess(world, catalog, pilotId, item, Now);
                RequireOpen(world, catalog, item, access);
            }
            return new(
                PilotInventoryStore.Read(catalog, item),
                includeContents ? ReadContents(world, catalog, item) : [],
                catalog.RequireItem(item.TypeId).Capacity ?? 0
            );
        }
    }

    public CargoContainerContents Preview(long pilotId, long itemId, long stationId, CargoContainerAccess access) =>
        Inspect(
            pilotId,
            itemId,
            (world, catalog, item) =>
            {
                RequireContentsAccess(world, catalog, pilotId, item, Now);
                RequireOpen(world, catalog, item, access);
                return new CargoContainerContents(
                    PilotInventoryStore.Read(catalog, item),
                    PilotInventoryStore.List(world, catalog, item.OwnerId, item.Id),
                    catalog.RequireItem(item.TypeId).Capacity ?? 0
                );
            },
            stationId
        );

    public IReadOnlyList<PersonalAssetName> Names(long pilotId, IReadOnlySet<long> itemIds)
    {
        if (LiveWorld.Find(database.Path) is not { } live || itemIds.Count == 0)
        {
            return [];
        }
        return live.Economy.Inspect<IReadOnlyList<PersonalAssetName>>(world =>
        {
            using CatalogDbContext catalog = new(database.CatalogPath);
            List<PersonalAssetName> names = [];
            foreach (long id in itemIds)
            {
                if (world.Set<SavedCargoContainer>().Find(id)?.Name is not { } name)
                {
                    continue;
                }
                try
                {
                    RequireAccess(world, catalog, pilotId, id);
                    names.Add(new(id, name));
                }
                catch (InvalidDataException)
                {
                    // Name-cache requests may mix accessible assets with arbitrary or stale location IDs.
                }
            }
            return names;
        });
    }

    public string Rename(long pilotId, long itemId, string name)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var item = RequireAccess(world, catalog, pilotId, itemId, administer: true);
        var settings = Settings(world, itemId);
        string result = CargoContainerRules.Name(name, catalog.RequireItem(item.TypeId).Name);
        if (settings.Name != result)
        {
            settings.Name = result;
            RecordAudit(world, catalog, item, pilotId, Now, new AuditEvent(CargoContainerAuditAction.SetName));
        }
        world.Commit();
        return result;
    }

    public bool HasPassword(long pilotId, long itemId, CargoContainerPasswordType type) =>
        Inspect(
            pilotId,
            itemId,
            (world, catalog, item) =>
            {
                CheckPasswordTarget(catalog, item, type);
                return Password(world.Set<SavedCargoContainer>().Find(itemId), type) is not null;
            }
        );

    public void SetPassword(long pilotId, long itemId, CargoContainerPasswordType type, string? oldPassword, string newPassword)
    {
        CargoContainerRules.CheckPassword(newPassword);
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var item = RequireAccess(world, catalog, pilotId, itemId, administer: true);
        CheckPasswordTarget(catalog, item, type);
        var settings = Settings(world, itemId);
        if (Password(settings, type) is { } current && current != oldPassword)
        {
            throw new InvalidDataException("The old container password is incorrect.");
        }
        if (type == CargoContainerPasswordType.General)
        {
            settings.GeneralPassword = newPassword;
        }
        else
        {
            settings.ConfigurationPassword = newPassword;
        }
        RecordAudit(world, catalog, item, pilotId, Now, new AuditEvent(CargoContainerAuditAction.SetPassword, (int)type));
        world.Commit();
    }

    public string? RetrievePassword(long pilotId, long itemId, CargoContainerPasswordType type) =>
        Inspect(
            pilotId,
            itemId,
            (world, catalog, item) =>
            {
                RequireAccess(world, catalog, pilotId, itemId, administer: true);
                CheckPasswordTarget(catalog, item, type);
                return Password(world.Set<SavedCargoContainer>().Find(itemId), type);
            }
        );

    public void EnterPassword(long pilotId, long itemId, CargoContainerPasswordType type, string password)
    {
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        long now = Now;
        var item = Require(world, catalog, pilotId, itemId, deployedAt: now);
        CheckPasswordTarget(catalog, item, type);
        bool accepted = Password(world.Set<SavedCargoContainer>().Find(itemId), type) is not { } current || current == password;
        RecordAudit(
            world,
            catalog,
            item,
            pilotId,
            now,
            new AuditEvent(CargoContainerAuditAction.EnterPassword, (int)type, Succeeded: accepted)
        );
        world.Commit();
        if (!accepted)
        {
            // The pinned wrapper retries the original call regardless of the EnterPassword reply value.
            throw new InvalidDataException("The container password is incorrect.");
        }
    }

    public CargoContainerConfiguration Configuration(long pilotId, long itemId, CargoContainerAccess access) =>
        Inspect(
            pilotId,
            itemId,
            (world, catalog, item) =>
            {
                CheckAuditContainer(catalog, item);
                var settings = world.Set<SavedCargoContainer>().Find(itemId);
                RequirePassword(settings, CargoContainerPasswordType.Configuration, access);
                return settings?.Configuration ?? CargoContainerConfiguration.None;
            }
        );

    public void Configure(long pilotId, long itemId, CargoContainerConfiguration configuration, CargoContainerAccess access)
    {
        CargoContainerRules.CheckConfiguration(configuration);
        using var world = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var item = RequireAccess(world, catalog, pilotId, itemId, administer: true);
        CheckAuditContainer(catalog, item);
        var settings = Settings(world, itemId);
        RequirePassword(settings, CargoContainerPasswordType.Configuration, access);
        if (settings.Configuration != configuration)
        {
            settings.Configuration = configuration;
            RecordAudit(world, catalog, item, pilotId, Now, new AuditEvent(CargoContainerAuditAction.Configure));
        }
        world.Commit();
    }

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();

    public bool CanObserveContents(long pilotId, long itemId, CargoContainerAccess access)
    {
        try
        {
            return Inspect(
                pilotId,
                itemId,
                (world, catalog, item) =>
                {
                    RequireContentsAccess(world, catalog, pilotId, item, Now);
                    RequireOpen(world, catalog, item, access);
                    return true;
                }
            );
        }
        catch (Exception error) when (error is InvalidDataException or CargoContainerPasswordRequiredException)
        {
            return false;
        }
    }

    private static void RequireContentsAccess(WorldAction world, CatalogDbContext catalog, long pilotId, OwnedItem item, long now)
    {
        if (item.OwnerId == pilotId || world.Set<SavedDeployedCargoContainer>().Find(item.Id) is not null)
        {
            return;
        }
        var office = CorporationStorageStore.LocalOffice(world, catalog, pilotId, item.LocationId, now);
        var corporation = CorporationRoleStore.Current(world, pilotId);
        var access = CorporationRoleStore.Effective(world, pilotId, corporation);
        if (!CorporationStorageRules.CanTake(access, office.StationId, corporation.StationId, item.FlagId))
        {
            throw new InvalidDataException("Division withdrawal rights are required to access these corporation container contents.");
        }
    }

    private T Inspect<T>(long pilotId, long itemId, Func<WorldAction, CatalogDbContext, OwnedItem, T> read, long? previewStation = null) =>
        Live.Economy.Inspect(
            world =>
            {
                using CatalogDbContext catalog = new(database.CatalogPath);
                return read(world, catalog, RequireAccess(world, catalog, pilotId, itemId, previewStation: previewStation));
            },
            new(pilots: [pilotId])
        );

    internal static OwnedItem Require(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long itemId,
        bool administer = false,
        long? previewStation = null,
        long? deployedAt = null
    )
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown pilot.");
        var item = world.Set<OwnedItem>().Find(itemId);
        if (item is not { Singleton: true } || !CargoContainerAssemblyRules.IsContainer(PilotInventoryStore.Read(catalog, item)))
        {
            throw new InvalidDataException("Choose an assembled cargo container.");
        }
        if (world.Set<SavedDeployedCargoContainer>().Find(itemId) is { } deployed)
        {
            if (deployedAt is not long now || previewStation is not null || administer && item.OwnerId != pilotId)
            {
                throw new InvalidDataException("Use the deployed cargo container from your ship in space.");
            }
            CargoContainerDeployment.RequireNear(world, catalog, pilot, item, deployed, now);
            return item;
        }
        if (item.OwnerId == pilotId)
        {
            if (
                !PilotInventoryStore.AccessibleItems(world, pilot, item.LocationId, item.FlagId)
                && !(
                    previewStation == item.LocationId
                    && item.FlagId == (int)InventoryFlag.Hangar
                    && catalog.FindStation(item.LocationId) is not null
                )
            )
            {
                throw new InvalidDataException("Use a container in an owned ship hold or hangar at your current location.");
            }
        }
        else if (item.OwnerId == pilot.CorporationId)
        {
            var office = CorporationStorageStore.LocalOffice(world, catalog, pilotId, item.LocationId, deployedAt);
            var corporation = CorporationRoleStore.Current(world, pilotId);
            var access = CorporationRoleStore.Effective(world, pilotId, corporation);
            if (
                !CorporationStorageRules.CanQuery(access, office.StationId, corporation.StationId, item.FlagId)
                || administer && !access.Roles.Has(CorporationRole.EquipmentConfig)
            )
            {
                throw new InvalidDataException("Corporation division query and equipment configuration rights are required.");
            }
        }
        else
        {
            throw new InvalidDataException("This container does not belong to you or your corporation.");
        }
        return item;
    }

    private OwnedItem RequireAccess(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long itemId,
        bool administer = false,
        long? previewStation = null
    ) => Require(world, catalog, pilotId, itemId, administer, previewStation, clock.GetUtcNow().UtcDateTime.ToFileTimeUtc());

    private static IReadOnlyList<InventoryItem> ReadContents(WorldAction world, CatalogDbContext catalog, OwnedItem root) =>
        world.Set<SavedDeployedCargoContainer>().Find(root.Id) is not null
            ? CargoContainerDeployment.Contents(world, catalog, root.Id)
            : PilotInventoryStore.List(world, catalog, root.OwnerId, root.Id);

    private static SavedCargoContainer Settings(WorldAction world, long itemId) =>
        world.Set<SavedCargoContainer>().Find(itemId) ?? world.Add(new SavedCargoContainer { ItemId = itemId }).Entity;

    private static string? Password(SavedCargoContainer? settings, CargoContainerPasswordType type) =>
        type == CargoContainerPasswordType.General ? settings?.GeneralPassword : settings?.ConfigurationPassword;

    private static void RequirePassword(SavedCargoContainer? settings, CargoContainerPasswordType type, CargoContainerAccess access)
    {
        if (settings is not null && Password(settings, type) is { } password && access.Password(type) != password)
        {
            throw new CargoContainerPasswordRequiredException(type, settings.ItemId);
        }
    }

    internal static void RequireOpen(WorldAction world, CatalogDbContext catalog, OwnedItem item, CargoContainerAccess access)
    {
        var settings = world.Set<SavedCargoContainer>().Find(item.Id);
        if (
            catalog.RequireItem(item.TypeId).GroupId == (int)PersonalAssetContainerGroup.SecureCargo
            || settings?.Configuration.HasFlag(CargoContainerConfiguration.PasswordToOpen) == true
        )
        {
            RequirePassword(settings, CargoContainerPasswordType.General, access);
        }
    }

    private static void CheckPasswordTarget(CatalogDbContext catalog, OwnedItem item, CargoContainerPasswordType type)
    {
        CargoContainerRules.CheckPasswordType(type);
        int group = catalog.RequireItem(item.TypeId).GroupId;
        if (
            !CargoContainerRules.SupportsPassword(group)
            || type == CargoContainerPasswordType.Configuration && group != (int)PersonalAssetContainerGroup.AuditLogSecure
        )
        {
            throw new InvalidDataException("This container does not support that password type.");
        }
    }

    private static void CheckAuditContainer(CatalogDbContext catalog, OwnedItem item)
    {
        if (catalog.RequireItem(item.TypeId).GroupId != (int)PersonalAssetContainerGroup.AuditLogSecure)
        {
            throw new InvalidDataException("Choose an audit log secure container to configure.");
        }
    }
}
