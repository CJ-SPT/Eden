using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Corporations;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Runtime.Economy;

namespace Eden.World.Structures;

internal sealed partial class StarbaseTowerStore
{
    public StarbasePermissions Permissions(long pilotId, long shipId, long towerId)
    {
        RequireEnabled();
        using CatalogDbContext catalog = new(database.CatalogPath);
        return WorldActionScope.Inspect(
            database,
            world => AccessPolicy(world, ConfigurableTower(world, catalog, pilotId, shipId, towerId).Id)
        );
    }

    public void SetPermissions(long pilotId, long shipId, long towerId, StarbasePermissions permissions)
    {
        RequireEnabled();
        permissions.Validate();
        using var action = new WorldActionScope(database, new(pilots: [pilotId], ships: [shipId]));
        var world = action.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var tower = ConfigurableTower(world, catalog, pilotId, shipId, towerId);
        if (AccessPolicy(world, tower.Id) == permissions)
        {
            return;
        }
        var entry =
            world.Set<SavedStarbasePermissions>().Find(tower.Id) ?? world.Add(new SavedStarbasePermissions { TowerId = tower.Id }).Entity;
        entry.Apply(permissions);
        NotifyFuelBayAfterCommit(world, tower.Id);
        action.Commit();
    }

    private static StarbasePermissions AccessPolicy(WorldAction world, long towerId) =>
        world.Set<SavedStarbasePermissions>().Find(towerId)?.Snapshot() ?? StarbasePermissions.Default;

    private static bool IsTowerAffiliate(WorldAction world, int owningCorporation, int pilotCorporation) =>
        owningCorporation == pilotCorporation
        || world.Set<SavedAllianceMember>().Find(owningCorporation) is { AllianceId: > 0 and var alliance }
            && world.Set<SavedAllianceMember>().Find(pilotCorporation)?.AllianceId == alliance;

    private static bool HasTowerAccess(WorldAction world, Pilot pilot, SavedStarbaseTower tower, StarbaseAccessLevel level)
    {
        if (world.Set<SavedCorporation>().Find(tower.CorporationId) is not { ClosedAt: null } owner)
        {
            return false;
        }
        bool sameCorporation = pilot.CorporationId == owner.Id;
        var roles = sameCorporation ? CorporationRoleStore.Effective(world, pilot.Id, owner).Roles : new();
        if (roles.Has(CorporationRole.StarbaseConfig))
        {
            return true;
        }
        return level switch
        {
            StarbaseAccessLevel.Corporation => sameCorporation,
            StarbaseAccessLevel.Alliance => IsTowerAffiliate(world, owner.Id, pilot.CorporationId),
            StarbaseAccessLevel.FuelTechnician => roles.Has(CorporationRole.StarbaseCaretaker),
            _ => false,
        };
    }

    private static void RequireTowerOperation(WorldAction world, ActivePilot pilot, SavedStarbaseTower tower, StarbaseAccessLevel level)
    {
        if (!HasTowerAccess(world, pilot.Pilot, tower, level))
        {
            throw new InvalidDataException("You do not have permission to change this control tower's deployment state.");
        }
    }
}
