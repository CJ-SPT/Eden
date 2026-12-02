using System.Collections.Immutable;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Mining;

namespace Eden.World.Exploration;

internal static class MiningGasGuardCatalog
{
    private const int Moth = 1351;
    private const int Thick = 1353;
    internal const int Frosty = 1354;
    private const int CrabSpider = 1355;
    internal const int SnowyOwl = 1358;
    private const int Shimmering = 1367;
    private const int Massive = 1368;
    private const int ArcticFox = 1374;

    private static readonly CatalogDefinition<CombatAnomalyDefinition?> s_guard = new("nebula-defenders", Load);

    internal static CombatAnomalyDefinition? Find(CatalogDbContext catalog, int dungeon) =>
        MiningSiteCatalog.Find(dungeon) is { Family: MiningFamily.Gas, Guarded: true, WormholeClasses: null }
            ? catalog.Definition(s_guard, dungeon)
            : null;

    private static CombatAnomalyDefinition? Load(CatalogDbContext catalog, int id)
    {
        if (
            catalog.Read(CatalogData.Client.Dungeons, (long)id) is not { FactionID: long factionId, Rooms.Count: 1 } dungeon
            || dungeon.Rooms.Values.Single().Objects is not { } objects
            || objects.Values.SingleOrDefault(o => o.ObjectID == dungeon.EntryObjectID)?.Position is not { } entry
        )
        {
            return null;
        }
        var faction =
            id is Shimmering or Massive or ArcticFox || factionId == SleeperRules.FactionId
                ? NpcPirateFaction.RogueDrones
                : (NpcPirateFaction)factionId;
        int corporation = checked((int)(catalog.Read(CatalogData.Client.Factions, (long)faction)?.CorporationID ?? 0));
        if (corporation <= 0)
        {
            return null;
        }
        var origin = Point(entry);
        List<AnomalySpawnAnchor> anchors = [];
        List<AnomalyNpcGroup> batteries = [];
        List<AnomalyNpcGroup> patrol = [];
        var roster = Patrol(id);
        foreach (var obj in objects.Values.Where(o => o.ObjectID.HasValue && o.Position is not null).OrderBy(o => o.ObjectID))
        {
            double range = obj.GuardCommand?.AggressionRange is > 0
                ? obj.GuardCommand.AggressionRange.Value
                : NpcEncounterDefinitions.VisibilityRange;
            var position = Point(obj.Position!) - origin;
            if (
                obj.TypeID is long typeId
                && catalog.FittingType(typeId)?.GroupId
                    is NpcEncounterDefinitions.SentryGroup
                        or NpcEncounterDefinitions.OverseerSentryGroup
            )
            {
                int sentry = checked((int)typeId);
                anchors.Add(new(obj.ObjectID!.Value, position, range, true, false, sentry));
                batteries.Add(new(1, 1, [sentry], false, false, true));
            }
            if (obj.Entities is { Count: > 0 } entities)
            {
                anchors.Add(new(obj.ObjectID!.Value, position, range, true, false));
                if (roster.IsEmpty)
                {
                    patrol.Add(new(entities.Count, entities.Count, StandardPatrol(faction), false, false, false));
                }
            }
        }
        if (!roster.IsEmpty)
        {
            patrol.AddRange(roster);
        }
        var groups = batteries
            .Concat(patrol)
            .Where(g => !g.Types.IsEmpty && g.Types.All(typeId => catalog.FittingType(typeId)?.CategoryId == 11))
            .ToImmutableArray();
        if (groups.IsEmpty)
        {
            return null;
        }
        var mining = MiningSiteCatalog.Find(id)!;
        return new(
            id,
            mining.NameId,
            mining.Difficulty,
            faction,
            corporation,
            mining.Name,
            SpacePosition.Zero,
            [new("Nebula defenders", groups)],
            []
        )
        {
            SpawnAnchors = anchors.ToImmutableArray(),
        };
    }

    private static ImmutableArray<AnomalyNpcGroup> Patrol(int dungeon) =>
        dungeon switch
        {
            // Reported transports and escorts whose native dungeon records only carry grouping IDs.
            Thick => [Group(3, 3, 11720), Group(4, 4, 17037, 17038)],
            Frosty => [Group(3, 3, 11720), Group(3, 3, 17037)],
            CrabSpider => [Group(3, 3, 11716), Group(3, 4, 16934, 16952)],
            SnowyOwl => [Group(3, 3, 11719), Group(3, 3, 16892, 16893)],
            Moth => [Group(3, 3, 11718), Group(3, 3, 24145)],
            ArcticFox => [Group(12, 12, 18073), Group(10, 10, 23502)],
            _ => [],
        };

    private static AnomalyNpcGroup Group(int minimum, int maximum, params int[] types) =>
        new(minimum, maximum, types.ToImmutableArray(), false, false, false);

    // For group IDs without public rosters, each authored group gets a small faction-appropriate patrol.
    private static ImmutableArray<int> StandardPatrol(NpcPirateFaction faction) =>
        faction switch
        {
            NpcPirateFaction.Guristas => [16991, 24145],
            NpcPirateFaction.Angels => [16875, 16892],
            NpcPirateFaction.BloodRaiders => [16929, 16934],
            NpcPirateFaction.Sansha => [17075, 24156],
            NpcPirateFaction.Serpentis => [17114, 17037],
            NpcPirateFaction.RogueDrones => [18073, 23502],
            _ => [],
        };

    private static SpacePosition Point(ClientAtomsParametersInputsItemDefaultValueObject position) =>
        new(position.X ?? 0, position.Y ?? 0, position.Z ?? 0);
}
