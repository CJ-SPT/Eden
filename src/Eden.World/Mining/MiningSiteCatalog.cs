using System.Collections.Frozen;
using System.Text.Json;
using Eden.Data.Catalog.Mining;
using Eden.Data.World.Mining;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Mining;
using Eden.World.Catalog;
using Eden.World.Runtime.Economy;

namespace Eden.World.Mining;

internal static class MiningSiteCatalog
{
    // Build 3662168 Shattered Debris Field. Its guaranteed shattered-system slot is independent of ordinary ore rotation.
    internal const int ShatteredDebrisDungeon = 5605;

    internal static int SlotDungeon(int dungeonId) => dungeonId == ShatteredDebrisDungeon ? dungeonId : 0;

    private static readonly Lazy<IReadOnlyList<MiningSiteDefinition>> s_sites = new(Load);
    internal static IReadOnlyList<MiningSiteDefinition> Sites => s_sites.Value;
    private static readonly Lazy<FrozenDictionary<int, MiningSiteDefinition>> s_byDungeon = new(() =>
        Sites.ToFrozenDictionary(site => site.DungeonId)
    );
    private static readonly Lazy<FrozenDictionary<MiningFamily, MiningSiteDefinition[]>> s_byFamily = new(() =>
        Sites.GroupBy(site => site.Family).ToFrozenDictionary(group => group.Key, group => group.ToArray())
    );
    private static readonly Lazy<FrozenSet<int>> s_gasTypes = new(() =>
        Sites.Where(s => s.Family == MiningFamily.Gas).SelectMany(s => s.Deposits).Select(d => d.TypeId).ToFrozenSet()
    );

    internal static bool SupportsGas(int typeId) => s_gasTypes.Value.Contains(typeId);

    internal static MiningSiteDefinition? Find(int dungeonId) => s_byDungeon.Value.GetValueOrDefault(dungeonId);

    internal static DamageVector? Blast(WorldAction world, long depositId)
    {
        if (
            !MiningSiteRules.IsDeposit(depositId)
            || world.Set<SavedMiningDeposit>().Find(depositId) is not { } deposit
            || world.Set<SavedMiningSite>().Find(deposit.SiteId) is not { Family: MiningFamily.Gas } site
            || Find(site.DungeonId) is not { } profile
        )
        {
            return null;
        }
        long index = depositId - MiningSiteRules.FirstDepositId - (site.Id - MiningSiteRules.FirstSiteId) * MiningSiteRules.DepositsPerSite;
        return index >= 0 && index < profile.Deposits.Count ? profile.Deposits[(int)index].GasBlast : null;
    }

    internal static IEnumerable<MiningSiteDefinition> Eligible(
        CatalogDbContext catalog,
        int systemId,
        int wormholeClass,
        MiningFamily family
    )
    {
        if (!s_byFamily.Value.TryGetValue(family, out var sites) || catalog.FindSystem(systemId) is not { } system)
        {
            return [];
        }
        double security = catalog.Definitions.SystemSecurity.GetValueOrDefault(systemId, double.NaN);
        var band = double.IsFinite(security) && security is >= -1 and <= 1 ? NpcSpawnRules.SecurityBand(security) : (NpcSecurityBand?)null;
        // The normal Empire and null belts are limited to K-space regions before Pochven.
        bool knownSpace = system.RegionId is >= 10000001 and <= 10000069;
        return sites.Where(site =>
            (!site.LowSecurityOnly || band == NpcSecurityBand.Low)
            && (
                site.Systems is { } systems && systems.Contains(systemId)
                || site.WormholeClasses is { } classes && classes.Contains(wormholeClass)
                || site.Regions.Contains(system.RegionId)
                || knownSpace && MatchesSecurity(site.Distribution, band)
            )
            && site.Deposits.All(deposit =>
                catalog.FittingType(deposit.TypeId) is { } type
                && (
                    MiningDefinitions.MatchesFamily(family, type.CategoryId, type.GroupId)
                    || site.DungeonId == PhasedMiningRules.Dungeon
                        && PhasedMiningRules.IsAsteroid(deposit.TypeId)
                        && catalog.FittingType(PhasedMiningRules.Prismaticite) is not null
                )
            )
        );
    }

    private static bool MatchesSecurity(MiningSiteDistribution distribution, NpcSecurityBand? band) =>
        distribution switch
        {
            MiningSiteDistribution.EmpireHighSecurity => band == NpcSecurityBand.High,
            MiningSiteDistribution.EmpireLowSecurity => band == NpcSecurityBand.Low,
            MiningSiteDistribution.KnownNullSecurity => band == NpcSecurityBand.Null,
            MiningSiteDistribution.KnownLowAndNullSecurity => band is NpcSecurityBand.Low or NpcSecurityBand.Null,
            _ => false,
        };

    private static IReadOnlyList<MiningSiteDefinition> Load()
    {
        using var stream = typeof(MiningSiteCatalog).Assembly.GetManifestResourceStream("Eden.World.MiningSites.json")!;
        var file =
            JsonSerializer.Deserialize<MiningSiteDefinitions>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Missing mining sites.");
        if (
            file.Build != CatalogSources.PinnedBuild
            || file.Sites.Select(s => s.DungeonId).Distinct().Count() != file.Sites.Count
            || file.Sites.Any(s =>
                s.Family is not (MiningFamily.Gas or MiningFamily.Ice or MiningFamily.Ore or MiningFamily.Phased)
                || (s.Family == MiningFamily.Ice && s.Systems is not { Count: > 0 })
                || (
                    s.WormholeClasses is { } classes
                    && (s.Family == MiningFamily.Ice || classes.Count == 0 || classes.Any(c => c is not (>= 1 and <= 6 or 12 or 13)))
                )
                || (s.Family is not (MiningFamily.Ore or MiningFamily.Phased) && s.Distribution != MiningSiteDistribution.Listed)
                || !Enum.IsDefined(s.Distribution)
                || s.Deposits.Count is < 1 or >= MiningSiteRules.DepositsPerSite
                || s.Deposits.Any(d => d.Quantity <= 0 || !float.IsFinite(d.Radius) || d.Radius < 0)
                || s.Deposits.Any(d => d.GasBlast is { } damage && (s.Family != MiningFamily.Gas || !(damage.Total > 0)))
            )
        )
        {
            throw new InvalidDataException("Invalid pinned mining-site definitions.");
        }
        return file.Sites;
    }
}
