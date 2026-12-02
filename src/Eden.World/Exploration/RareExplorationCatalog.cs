using System.Collections.Immutable;
using Eden.Data.Catalog.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;

namespace Eden.World.Exploration;

internal static class RareExplorationCatalog
{
    private const int Generator = 34315;
    private const int PressureControl = 34301;
    private const int DefenseControl = 34305;
    private const int CoordinateControl = 34375;
    private const int RerouteControl = 34406;
    private const int MangledDepot = 34299;
    private const int DentedDepot = 34300;
    private const int IntactDepot = 34378;
    private const int PristineDepot = 34385;
    private const int EncryptedKeyStorage = 57560;
    private const int SecurityVault = 57561;

    private static readonly int[] s_droneDungeons = [2585, 2587, 2588, 2598, 2600, 2601, 2602, 2603, 2604, 2605, 2606, 2607];
    private static readonly int[] s_labDungeons = [2552, 2559, 2561, 2563];
    private static readonly CatalogDefinition<ImmutableArray<ExplorationDefinition>> s_sites = new("rare-exploration", Load);

    internal static ImmutableArray<ExplorationDefinition> Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_sites);

    private static ImmutableArray<ExplorationDefinition> Load(CatalogDbContext catalog, int unused)
    {
        List<ExplorationDefinition> sites = [];
        AddCache(RareExplorationRules.LimitedSleeperCache, 0, PressureControl, null);
        AddCache(RareExplorationRules.StandardSleeperCache, 1, DefenseControl, CoordinateControl);
        AddCache(RareExplorationRules.SuperiorSleeperCache, 2, DefenseControl, RerouteControl);
        foreach (int id in s_droneDungeons)
        {
            AddResearch(id, RareExplorationKind.DroneResearch, HackingRules.ContainerGroup, 2, 3);
        }
        foreach (int id in s_labDungeons)
        {
            AddResearch(id, RareExplorationKind.ChemicalLab, RareExplorationRules.StructureContainerGroup, 1, 4);
        }
        if (catalog.Read(CatalogData.Client.Dungeons, (long)RareExplorationRules.AegisSecurityFacility) is { } facility)
        {
            int nameId = checked((int)facility.DungeonNameID!.Value);
            sites.Add(
                new(
                    RareExplorationRules.AegisSecurityFacility,
                    nameId,
                    Name(nameId),
                    checked((int)facility.FactionID!.Value),
                    ExplorationKind.Data,
                    1,
                    3,
                    [
                        Container(EncryptedKeyStorage, new(2_000, 0, 0), ExplorationControl.ArchiveAccess),
                        Container(SecurityVault, new(32_000, -6_000, 2_000), unlockAfter: 0, analyzer: ExplorationKind.Data),
                    ]
                )
                {
                    RareKind = RareExplorationKind.AegisVault,
                }
            );
        }
        return sites.ToImmutableArray();

        void AddCache(int id, int tier, int shutdown, int? archive)
        {
            if (catalog.Read(CatalogData.Client.Dungeons, (long)id) is not { } dungeon)
            {
                return;
            }
            var controls = new List<ExplorationContainerDefinition>
            {
                Container(Generator, new(1_500, 0, 0), ExplorationControl.Entry),
                Container(shutdown, new(11_000, -4_000, 1_000), ExplorationControl.HazardShutdown, 0),
                Container(MangledDepot, new(17_000, 2_000, -4_000), unlockAfter: 0),
                Container(DentedDepot, new(21_000, 5_000, 0), unlockAfter: 0),
            };
            if (archive is int access)
            {
                controls.Add(Container(access, new(28_000, -9_000, 1_500), ExplorationControl.ArchiveAccess, 0));
                controls.Add(Container(IntactDepot, new(34_000, -3_000, -4_000), unlockAfter: 4));
                controls.Add(Container(PristineDepot, new(39_000, 0, 5_000), unlockAfter: 4));
            }
            if (tier == 2)
            {
                controls.Add(Container(PristineDepot, new(46_000, 11_000, -3_000), unlockAfter: 4) with { Difficulty = 5 });
            }
            int nameId = checked((int)dungeon.DungeonNameID!.Value);
            sites.Add(
                new(
                    id,
                    nameId,
                    Name(nameId),
                    checked((int)dungeon.FactionID!.Value),
                    ExplorationKind.Data,
                    tier,
                    tier == 2 ? 5 : 4,
                    controls
                )
                {
                    RareKind = RareExplorationKind.SleeperCache,
                }
            );
        }

        void AddResearch(int id, RareExplorationKind kind, int group, int band, int count)
        {
            if (catalog.Read(CatalogData.Client.Dungeons, (long)id) is not { } dungeon)
            {
                return;
            }
            var types = dungeon
                .Rooms!.Values.SelectMany(room => room.Objects!.Values)
                .Where(obj => obj.TypeID is long type && catalog.FittingType(checked((int)type))?.GroupId == group)
                .Select(obj => checked((int)obj.TypeID!.Value))
                .Order()
                .ToArray();
            if (types.Length != count)
            {
                throw new InvalidDataException($"Unexpected rare exploration research containers for dungeon {id}.");
            }
            var containers = types
                .Select(
                    (type, index) =>
                        Container(type, new(1_500 + 7_000 * index, 4_000 * (index % 2), -2_500 * index), analyzer: ExplorationKind.Data)
                )
                .ToArray();
            int nameId = checked((int)dungeon.DungeonNameID!.Value);
            int faction =
                kind == RareExplorationKind.DroneResearch ? (int)NpcPirateFaction.RogueDrones : checked((int)dungeon.FactionID!.Value);
            sites.Add(
                new(id, nameId, Name(nameId), faction, ExplorationKind.Data, band, checked((int)dungeon.Difficulty!.Value), containers)
                {
                    RareKind = kind,
                }
            );
        }

        string Name(int id) => catalog.Require(CatalogData.Client.LocalizationFsdEnUs, (long)id).Text!.Trim();

        ExplorationContainerDefinition Container(
            int type,
            SpacePosition position,
            ExplorationControl control = ExplorationControl.None,
            int? unlockAfter = null,
            ExplorationKind? analyzer = null
        )
        {
            var attributes = catalog.FittingAttributes(type);
            if (attributes.GetValueOrDefault((DogmaAttributeId)GhostSiteRules.HackingEnabledAttribute) != 1)
            {
                throw new InvalidDataException($"Rare exploration type {type} cannot be hacked in the pinned build.");
            }
            return new(type, checked((int)attributes[(DogmaAttributeId)GhostSiteRules.HackingDifficultyAttribute]), position)
            {
                AnalyzerKind = analyzer ?? (control == ExplorationControl.None ? ExplorationKind.Relic : ExplorationKind.Data),
                Control = control,
                UnlockAfter = unlockAfter,
            };
        }
    }
}
