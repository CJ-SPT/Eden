using System.Collections.Frozen;
using Eden.Data.Catalog;
using Eden.Data.Catalog.Mining;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;

namespace Eden.World.Mining;

internal sealed record BulwarkMiningProfile(int FactionId, MiningSiteDefinition Regular, MiningSiteDefinition Small);

internal static class BulwarkMiningCatalog
{
    private sealed record Reserve(int Regular, int Small, int OreTypeId, MiningResourceGroup Group, int[] Systems);

    // The build 3662168 SDE MineOre objectives enumerate these Bulwark systems by ore group.
    private static readonly Reserve[] s_reserves =
    [
        new(
            14036,
            14245,
            92565,
            MiningResourceGroup.Raspite,
            [30002969, 30002970, 30002971, 30002972, 30002973, 30002974, 30003064, 30003065, 30003066]
        ),
        new(
            14039,
            14246,
            92566,
            MiningResourceGroup.Polycrase,
            [30002794, 30002795, 30002798, 30002799, 30045321, 30045322, 30045323, 30045324, 30045325, 30045326, 30045327]
        ),
        new(
            14040,
            14247,
            92567,
            MiningResourceGroup.Moissanite,
            [30003788, 30003830, 30003831, 30003832, 30005308, 30005309, 30005310, 30005311, 30005312, 30005313, 30005314]
        ),
        new(
            14041,
            14249,
            92568,
            MiningResourceGroup.Kangite,
            [30002051, 30002054, 30002055, 30002506, 30002507, 30002508, 30002509, 30002512, 30002513]
        ),
    ];

    private static readonly CatalogDefinition<FrozenDictionary<int, BulwarkMiningProfile>> s_profiles = new("bulwark-mining", Load);

    internal static FrozenDictionary<int, BulwarkMiningProfile> Profiles(CatalogProvider catalog) => catalog.GlobalDefinition(s_profiles);

    internal static IEnumerable<int> OreTypes => s_reserves.Select(reserve => reserve.OreTypeId);

    private static FrozenDictionary<int, BulwarkMiningProfile> Load(CatalogDbContext catalog, int unused)
    {
        Dictionary<int, BulwarkMiningProfile> profiles = [];
        foreach (var reserve in s_reserves)
        {
            if (
                catalog.FittingType(reserve.OreTypeId) is not { } type
                || type.GroupId != (int)reserve.Group
                || type.CategoryId != AsteroidDefinitions.Category
            )
            {
                continue;
            }
            var regular = catalog.Read(CatalogData.Client.Dungeons, (long)reserve.Regular);
            var small = catalog.Read(CatalogData.Client.Dungeons, (long)reserve.Small);
            double volume = catalog.Read(CatalogData.Client.Types, (long)type.Id)?.Volume ?? 0;
            if (
                regular?.DungeonID != reserve.Regular
                || small?.DungeonID != reserve.Small
                || regular.FactionID is not > 0
                || regular.FactionID != small?.FactionID
                || Definition(regular, type, volume) is not { } largeSite
                || Definition(small, type, volume) is not { } smallSite
            )
            {
                continue;
            }
            BulwarkMiningProfile profile = new(checked((int)regular.FactionID.Value), largeSite, smallSite);
            foreach (int system in reserve.Systems)
            {
                if (catalog.CelestialsInSystem(system).Any())
                {
                    profiles.Add(system, profile);
                }
            }
        }
        return profiles.ToFrozenDictionary();
    }

    private static MiningSiteDefinition? Definition(ClientDungeons? dungeon, CatalogItemDefinition type, double volume)
    {
        if (
            dungeon is not { ArchetypeID: MiningSiteRules.OreArchetype, DungeonID: long id, DungeonNameID: > 0, Rooms.Count: 1 }
            || dungeon.Rooms.Values.Single().Objects is not { } objects
            || objects.Values.SingleOrDefault(o => o.ObjectID == dungeon.EntryObjectID)?.Position is not { } entry
        )
        {
            return null;
        }
        var origin = Position(entry);
        var rocks = objects.Values.Where(o => o.TypeID == type.Id && o is { Radius: >= 1, Position: not null });
        var deposits = rocks
            .OrderBy(o => o.ObjectID)
            .Select(o => new MiningDepositDefinition(
                type.Id,
                Position(o.Position!) - origin,
                checked((long)o.Radius!.Value),
                DungeonObjectGeometry.Radius(type.CategoryId, type.Radius, o.Radius, volume)
            ))
            .ToArray();
        return deposits.Length is > 0 and < MiningSiteRules.DepositsPerSite
            ? new(
                checked((int)id),
                checked((int)dungeon.DungeonNameID.Value),
                "",
                MiningFamily.Bulwark,
                checked((int)(dungeon.Difficulty ?? 1)),
                [],
                deposits
            )
            : null;
    }

    private static SpacePosition Position(ClientAtomsParametersInputsItemDefaultValueObject position) =>
        new(position.X ?? 0, position.Y ?? 0, position.Z ?? 0);
}
