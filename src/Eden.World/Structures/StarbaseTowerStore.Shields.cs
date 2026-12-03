using Eden.Data.World.Alliances;
using Eden.Data.World.Structures;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    // Build 3662168 dogma.const and the mounted control tower type attributes.
    private const DogmaAttributeId ShieldRadius = (DogmaAttributeId)680;

    public void Configure(long pilotId, long shipId, long towerId, StarbaseShieldConfiguration configuration)
    {
        RequireEnabled();
        if (configuration.Password is { } secret)
        {
            CheckShieldPassword(secret, allowEmpty: false);
        }
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var tower = ConfigurableTower(world, catalog, pilotId, shipId, towerId);
        _ = ShieldProfile(catalog, tower.TypeId);
        var field = world.Set<SavedStarbaseForceField>().Find(towerId);
        if (field is null)
        {
            if (configuration.Password is null)
            {
                throw new InvalidDataException("Choose a password before configuring this control tower force field.");
            }
            field = world
                .Add(
                    new SavedStarbaseForceField
                    {
                        TowerId = tower.Id,
                        BallId = world.NextItemId(),
                        AllowCorporation = true,
                        AllowAlliance = true,
                    }
                )
                .Entity;
        }
        if (configuration.Password is { } password)
        {
            StarbaseShipCredentials.ChangePassword(field, password);
        }
        field.AllowCorporation = configuration.AllowCorporation ?? field.AllowCorporation;
        field.AllowAlliance = configuration.AllowAlliance ?? field.AllowAlliance;
        action.Commit();
    }

    public void SetShipPassword(long pilotId, long shipId, string password)
    {
        RequireEnabled();
        CheckShieldPassword(password, allowEmpty: true);
        var owner = LiveWorld.Find(database.Path) ?? throw new InvalidDataException("The world is not running.");
        using var ownership = owner.EnterPersistence("change ship shield password");
        using CatalogDbContext catalog = new(database.CatalogPath);
        owner.Economy.Inspect(world => _ = Active(world, catalog, pilotId, shipId));
        owner.StarbaseCredentials.Set(pilotId, shipId, password);
    }

    public void ClearShipPassword(long pilotId, long shipId) => LiveWorld.Find(database.Path)?.StarbaseCredentials.Clear(pilotId, shipId);

    private static void CheckShieldPassword(string password, bool allowEmpty)
    {
        if (
            password.Length > StarbaseTowerRules.MaximumPasswordLength
            || !allowEmpty && password.Length == 0
            || password.Any(char.IsControl)
        )
        {
            throw new InvalidDataException("Use a starbase force field password of at most 50 characters without control characters.");
        }
    }

    private static float ShieldProfile(CatalogDbContext catalog, int towerTypeId)
    {
        var type = catalog.FittingType(StarbaseTowerRules.ForceFieldType);
        double radius = PilotFittingStore.ReadAttributes(catalog, towerTypeId).GetValueOrDefault(ShieldRadius);
        if (type is not { GroupId: StarbaseTowerRules.ForceFieldGroup } || !double.IsFinite(radius) || radius is <= 0 or > float.MaxValue)
        {
            throw new InvalidDataException("The mounted catalog has no valid force field for this control tower.");
        }
        return (float)radius;
    }

    private static StaticSpaceObject? ForceField(WorldAction world, CatalogDbContext catalog, SavedStarbaseTower tower)
    {
        if (tower.State != StarbasePositionState.Online || world.Set<SavedStarbaseForceField>().Find(tower.Id) is not { } field)
        {
            return null;
        }
        int? alliance = field.AllowAlliance ? world.Set<SavedAllianceMember>().Find(tower.CorporationId)?.AllianceId : null;
        return new(
            field.BallId,
            StarbaseTowerRules.ForceFieldType,
            StarbaseTowerRules.ForceFieldGroup,
            (int)InventoryCategory.Celestial,
            tower.CorporationId,
            Position(tower),
            ShieldProfile(catalog, tower.TypeId)
        )
        {
            Name = catalog.RequireItem(StarbaseTowerRules.ForceFieldType).Name,
            Solid = false,
            StarbaseForceField = new(tower.Id, tower.Id, field.AllowCorporation ? tower.CorporationId : null, alliance),
        };
    }

    internal static IReadOnlyList<StaticSpaceObject> Fields(WorldAction world, CatalogDbContext catalog, int system) =>
        world
            .Filter<SavedStarbaseTower>(tower => tower.SystemId == system && tower.State == StarbasePositionState.Online)
            .AsEnumerable()
            .Select(tower => ForceField(world, catalog, tower))
            .OfType<StaticSpaceObject>()
            .OrderBy(field => field.Id)
            .ToArray();
}
