using System.Collections.Frozen;
using System.Text.Json;
using Eden.Data.Catalog.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;
using Eden.World.Storage;

namespace Eden.World.Exploration;

internal sealed record WormholeType(
    int Id,
    int TargetClass,
    double LifetimeMinutes,
    double TotalMass,
    double Regeneration,
    double JumpMass
);

internal sealed record WormholeSystem(int Id, int Class, SpacePosition Anchor, int? NebulaId);

internal sealed record WormholeSlot(long Id, int Source, int Type, int InitialDestination = 0);

internal sealed record WormholeAuthority(
    FrozenDictionary<int, WormholeType> Types,
    FrozenDictionary<int, WormholeSystem> Systems,
    FrozenDictionary<int, WormholeSystem[]> Classes,
    FrozenDictionary<int, WormholeSlot[]> Slots
);

internal static class WormholeCatalog
{
    private const int FrigateRoamer = 34439; // A009.
    private const int HighSecThera = 34338; // T458.
    private const int LowSecThera = 34366; // M164.
    private const int NullSecThera = 34367; // L031.
    private const int ClassOneThera = 34371; // F353.
    private const int ClassTwoOrThreeThera = 34372; // F135.
    private const int FirstDrifterEntrance = 35650; // S877/B735/V928/C414/R259.
    private const int SpecialWandererSpacing = 127;
    private static readonly Lazy<WormholeRouteDefinitions> s_definitions = new(LoadRoutes);
    private static readonly CatalogDefinition<WormholeAuthority> s_authority = new("wormhole-authority", Load);

    internal static WormholeAuthority Read(CatalogDbContext catalog) => catalog.GlobalDefinition(s_authority);

    internal static WormholeRouteDefinitions Routes => s_definitions.Value;

    private static WormholeRouteDefinitions LoadRoutes()
    {
        using var input = typeof(WormholeRouteDefinitions).Assembly.GetManifestResourceStream("Eden.Data.WormholeRoutes.json")!;
        var result = JsonSerializer.Deserialize<WormholeRouteDefinitions>(input, JsonSerializerOptions.Web);
        return result is { Build: CatalogSources.PinnedBuild } ? result : throw new InvalidDataException("Invalid pinned wormhole routes.");
    }

    private static WormholeAuthority Load(CatalogDbContext catalog, int unused)
    {
        Dictionary<int, WormholeType> types = [];
        foreach (
            var type in catalog.Definitions.Items.Values.Where(t => t.GroupId == WormholeRules.Group && t.Id != WormholeRules.ExitType)
        )
        {
            var attributes = catalog.FittingAttributes(type.Id);
            double Attribute(int id) => attributes.GetValueOrDefault((DogmaAttributeId)id);
            var profile = new WormholeType(
                type.Id,
                (int)Attribute(WormholeRules.TargetClassAttribute),
                Attribute(WormholeRules.LifetimeAttribute),
                Attribute(WormholeRules.TotalMassAttribute),
                Attribute(WormholeRules.RegenerationAttribute),
                Attribute(WormholeRules.JumpMassAttribute)
            );
            if (WormholeRules.IsConnectionClass(profile.TargetClass) && profile is { LifetimeMinutes: > 0, TotalMass: > 0, JumpMass: > 0 })
            {
                types.Add(type.Id, profile);
            }
        }
        var anchors = catalog.FirstCelestialPositions();
        var regions = catalog.Records(CatalogData.Client.Regions);
        Dictionary<int, WormholeSystem> systems = [];
        foreach (var (id, source) in catalog.Records(CatalogData.Client.Systems))
        {
            if (catalog.FindSystem((int)id) is not { } mapped || !anchors.TryGetValue((int)id, out var anchor))
            {
                continue;
            }
            bool knownRegion = Enum.IsDefined((NpcRegion)mapped.RegionId);
            int @class = (int)(source.WormholeClassID ?? 0);
            // Some ordinary nullsec records omit the class but carry their native security classification.
            if (@class == 0 && knownRegion && !string.IsNullOrEmpty(source.SecurityClass))
            {
                @class = (source.SecurityStatus ?? source.PseudoSecurity) switch
                {
                    >= .45 => 7,
                    > 0 => 8,
                    <= 0 => 9,
                    _ => 0,
                };
            }
            if (!WormholeRules.IsConnectionClass(@class) || WormholeRules.IsKnownSpaceClass(@class) && !knownRegion)
            {
                continue;
            }
            int? nebula = (int?)regions.GetValueOrDefault(mapped.RegionId)?.NebulaID;
            systems.Add((int)id, new((int)id, @class, anchor, nebula));
        }
        var classes = systems.Values.GroupBy(s => s.Class).ToFrozenDictionary(g => g.Key, g => g.OrderBy(s => s.Id).ToArray());
        var observatories = Routes
            .Observatories.Where(systems.ContainsKey)
            .Select((system, index) => (system, index))
            .ToDictionary(pair => pair.system, pair => pair.index);
        Dictionary<int, WormholeSlot[]> slots = [];
        foreach (var system in systems.Values)
        {
            List<WormholeSlot> selected = [];
            if (Routes.Statics.TryGetValue(system.Id, out var statics))
            {
                for (int index = 0; index < statics.Length; index++)
                {
                    Add(index, statics[index]);
                }
            }
            else if (WormholeRules.IsKnownSpaceClass(system.Class))
            {
                int[] candidates = system.Class switch
                {
                    7 => [30579, 30583, 30584, 30644, 30645], // Z971/R943/X702/M555/B041 wanderers.
                    8 => [30579, 30583, 30584, 30675, 30676],
                    _ => [30579, 30583, 30584, 30643, 30646],
                };
                var available = candidates.Where(HasDestination).ToArray();
                var (preferred, initial) = system.Id switch
                {
                    30002813 => (30583, 31000356),
                    30001398 => (30584, 31000881),
                    30005000 => (30675, 31001880),
                    _ => (0, 0),
                };
                if (available.Contains(preferred))
                {
                    Add(0, preferred, initial);
                }
                else if (available.Length > 0)
                {
                    Add(0, available[system.Id % available.Length]);
                }
            }

            // These sparse departure slots supply native inbound wandering families. Universe density is an Eden policy.
            if (system.Id % SpecialWandererSpacing == 0)
            {
                int thera = system.Class switch
                {
                    1 => ClassOneThera,
                    2 or 3 => ClassTwoOrThreeThera,
                    7 => HighSecThera,
                    8 => LowSecThera,
                    9 => NullSecThera,
                    _ => 0,
                };
                Add(8, thera);
                if (system.Class is >= 1 and <= 6 or 9)
                {
                    Add(9, FrigateRoamer);
                }
            }
            if (WormholeRules.IsKnownSpaceClass(system.Class) && observatories.TryGetValue(system.Id, out int observatory))
            {
                Add(7, FirstDrifterEntrance + observatory % (WormholeRules.LastDrifterClass - WormholeRules.FirstDrifterClass + 1));
            }
            slots.Add(system.Id, selected.ToArray());

            bool HasDestination(int type) =>
                types.TryGetValue(type, out var profile)
                && classes.TryGetValue(profile.TargetClass, out var targets)
                && (targets.Length > 1 || targets[0].Id != system.Id);

            void Add(int index, int type, int destination = 0)
            {
                if (HasDestination(type))
                {
                    selected.Add(new((long)system.Id * 10 + index, system.Id, type, destination));
                }
            }
        }
        return new(types.ToFrozenDictionary(), systems.ToFrozenDictionary(), classes, slots.ToFrozenDictionary());
    }
}
