using System.Collections.Frozen;
using System.Collections.Immutable;
using Eden.Gameplay.Docking;
using Eden.Gameplay.FactionWarfare;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;

namespace Eden.World.FactionWarfare;

internal static class WarzoneShipcasterCatalog
{
    // Keep runtime identities outside the other militia and exploration ranges.
    private const long FirstLauncher = 8_760_000_000_000;
    private const long FirstLandingPad = 8_761_000_000_000;
    private const int StargateGroup = 10;
    private const double PlacementOffset = 400_000;

    private static readonly CatalogDefinition<ShipcasterNetwork> s_network = new("warzone-shipcaster-network", Load);

    internal static ShipcasterNetwork Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_network);

    private static ShipcasterNetwork Load(CatalogDbContext catalog, int _)
    {
        var launchers = new Dictionary<int, ShipcasterLauncher>();
        var pads = new Dictionary<int, ShipcasterPad>();
        foreach (var (faction, system) in FactionWarzoneCatalog.Headquarters)
        {
            // Types and body IDs are from build 3662168. CCP's 21.04 and 21.05 notes give the Caldari,
            // Gallente and Minmatar planet numbers. The Imperial militia station anchors the remaining placement.
            var (launcherType, padType, anchorId) = faction switch
            {
                MilitiaFaction.Amarr => (76465, 75928, 60015137),
                MilitiaFaction.Caldari => (76466, 75929, 40348590), // Onnamon III.
                MilitiaFaction.Gallente => (76467, 75930, 40240006), // Intaki IV.
                MilitiaFaction.Minmatar => (76468, 75931, 40131120), // Amo III.
                _ => throw new InvalidDataException("Unknown empire shipcaster faction."),
            };
            if (catalog.FindSystem(system) is null || catalog.FittingType(launcherType) is null || catalog.FittingType(padType) is null)
            {
                continue;
            }
            var destinations = FactionWarzoneCatalog
                .Roster.Where(seed => seed.OriginalOccupier == faction && catalog.FindSystem(seed.SystemId) is not null)
                .OrderByDescending(seed =>
                    seed.Neighbors.Any(neighbor => FactionWarzoneCatalog.Systems[neighbor].OriginalOccupier != faction)
                )
                .ThenBy(seed => seed.SystemId)
                .Take(WarzoneShipcasterRules.MaximumLinks)
                .Select(seed => new ShipcasterPad(
                    seed.SystemId,
                    faction,
                    Body(seed.SystemId, FirstLandingPad + seed.SystemId, padType, 0, faction)
                ))
                .ToImmutableArray();
            launchers.Add(
                system,
                new(system, faction, Body(system, FirstLauncher + system, launcherType, anchorId, faction), destinations)
            );
            foreach (var pad in destinations)
            {
                pads.Add(pad.SystemId, pad);
            }
        }
        return new(launchers.ToFrozenDictionary(), pads.ToFrozenDictionary());

        StaticSpaceObject Body(int systemId, long itemId, int typeId, int anchorId, MilitiaFaction faction)
        {
            var type = catalog.RequireItem(typeId);
            var geometry = SystemObjects.Geometry(catalog, systemId);
            var anchor =
                geometry.FirstOrDefault(body => body.Id == anchorId) ?? geometry.FirstOrDefault(body => body.GroupId == StargateGroup);
            var point = TranslocationRules.Arrival(
                new(
                    itemId,
                    SystemObjects.FindSystem(catalog, systemId),
                    null,
                    (anchor?.Position ?? SpacePosition.Zero) + new SpacePosition(0, (anchor?.Radius ?? 0) + PlacementOffset, 0),
                    0
                )
                {
                    Coordinate = true,
                },
                type.Radius ?? 0,
                geometry
            );
            return new(itemId, typeId, type.GroupId, type.CategoryId, (int)faction, point, (float)(type.Radius ?? 0))
            {
                Name = type.Name,
                Collision = StaticCollisionCatalog.Read(catalog, typeId),
            };
        }
    }
}

internal sealed record ShipcasterNetwork(
    FrozenDictionary<int, ShipcasterLauncher> Launchers,
    FrozenDictionary<int, ShipcasterPad> LandingPads
);

internal sealed record ShipcasterLauncher(
    int SystemId,
    MilitiaFaction Faction,
    StaticSpaceObject Body,
    ImmutableArray<ShipcasterPad> LandingPads
);

internal sealed record ShipcasterPad(int SystemId, MilitiaFaction Faction, StaticSpaceObject Body);
