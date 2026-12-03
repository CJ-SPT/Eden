using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;
using Eden.Gameplay.Combat;
using Eden.World.Catalog;
using Eden.World.Sovereignty;

namespace Eden.World.Combat;

internal static partial class EssReserveKeys
{
    private static readonly CatalogDefinition<FrozenDictionary<int, EssReserveKey[]>> Keys = new(
        "ess-reserve-keys",
        (catalog, _) => Load(catalog)
    );

    internal static IReadOnlyList<EssReserveKey> Read(CatalogProvider catalog, int systemId) =>
        SovereigntyStore.System(catalog, systemId) is { } system
            ? catalog.GlobalDefinition(Keys).GetValueOrDefault(system.RegionId) ?? []
            : [];

    private static FrozenDictionary<int, EssReserveKey[]> Load(CatalogDbContext catalog)
    {
        // The client omits server-side location lists. CCP's localized item descriptions identify the regions of each key.
        List<(int Region, EssReserveKey Key)> keys = [];
        foreach (var row in catalog.Definitions.Pin(CatalogData.Client.Essreservekeys).Values)
        {
            if (
                row is not { KeyTypeID: > 0 and <= int.MaxValue and var id, TotalPulses: 15 or 45 }
                || catalog.Definitions.Find(CatalogData.Client.Types, id)?.DescriptionID is not long description
                || catalog.Definitions.Find(CatalogData.Client.LocalizationFsdEnUs, description)?.Text is not { } text
            )
            {
                continue;
            }
            var key = new EssReserveKey((int)id, (int)row.TotalPulses.Value);
            var regions = RegionLink()
                .Matches(text)
                .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))
                .Distinct();
            foreach (int region in regions)
            {
                keys.Add((region, key));
            }
        }
        return keys.GroupBy(item => item.Region)
            .ToFrozenDictionary(
                group => group.Key,
                group => group.Select(item => item.Key).OrderBy(key => key.Pulses).ThenBy(key => key.TypeId).ToArray()
            );
    }

    [GeneratedRegex("showinfo:3//([0-9]{8})(?![0-9])", RegexOptions.CultureInvariant)]
    private static partial Regex RegionLink();
}
