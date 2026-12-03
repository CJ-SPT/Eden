using System.Collections.Frozen;
using Eden.Data.Catalog;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;

namespace Eden.World.Flight;

internal static class StarterShipcasterCatalog
{
    private const long FirstLauncher = 8_762_000_000_000;
    private const double PlacementOffset = 400_000;
    private const int StargateGroup = 10;

    // The Cradle of War notes identify the four origin systems. Pinned build 3662168
    // spacecomponentsbytype associates each launcher type with its endpoint and station.
    private static readonly FrozenDictionary<int, (int TypeId, MilitiaFaction Faction)> s_origins = new Dictionary<
        int,
        (int, MilitiaFaction)
    >
    {
        [30100084] = (93968, MilitiaFaction.Amarr), // Ichorah
        [30100070] = (93980, MilitiaFaction.Caldari), // Tatrys
        [30100063] = (93984, MilitiaFaction.Gallente), // Mondaekus
        [30100077] = (94018, MilitiaFaction.Minmatar), // Dettisolin
    }.ToFrozenDictionary();

    private static readonly CatalogDefinition<StarterShipcasterRoute?> s_route = new("starter-shipcaster-route", Load);

    internal static StarterShipcasterRoute? Route(CatalogDbContext catalog, int origin) =>
        s_origins.ContainsKey(origin) ? catalog.Definition(s_route, origin) : null;

    private static StarterShipcasterRoute? Load(CatalogDbContext catalog, int origin)
    {
        var (typeId, faction) = s_origins[origin];
        var launcherComponent = catalog
            .Read(CatalogData.Client.Spacecomponentsbytype, (long)typeId)
            ?.GetValueOrDefault("starterShipcaster");
        if (
            launcherComponent?.GetValueOrDefault("destinationID") is not ClientSpacecomponentsbytypeValueValueChoiceLong destination
            || destination.Value is <= 0 or > int.MaxValue
            || launcherComponent.GetValueOrDefault("landingPadID") is not ClientSpacecomponentsbytypeValueValueChoiceLong landingId
            || catalog.FindSystem((int)destination.Value) is null
            || catalog.FindSystem(origin) is null
            || catalog.FittingType(typeId) is not { } type
        )
        {
            return null;
        }
        var landing = SystemObjects.Geometry(catalog, (int)destination.Value).FirstOrDefault(body => body.Id == landingId.Value);
        var geometry = SystemObjects.Geometry(catalog, origin);
        var anchor = geometry.FirstOrDefault(body => body.GroupId == StargateGroup) ?? geometry.FirstOrDefault();
        if (landing is null || anchor is null)
        {
            return null;
        }
        long id = FirstLauncher + origin;
        float radius = (float)(type.Radius ?? 0);
        var system = SystemObjects.FindSystem(catalog, origin);
        var position = TranslocationRules.Arrival(
            new(id, system, null, anchor.Position + new SpacePosition(0, anchor.Radius + PlacementOffset, 0), 0) { Coordinate = true },
            radius,
            geometry
        );
        var launcher = new StaticSpaceObject(id, type.Id, type.GroupId, type.CategoryId, (int)faction, position, radius)
        {
            Name = type.Name,
            Collision = StaticCollisionCatalog.Read(catalog, typeId),
        };
        return new(origin, launcher, landing, SystemObjects.FindSystem(catalog, (int)destination.Value));
    }
}
