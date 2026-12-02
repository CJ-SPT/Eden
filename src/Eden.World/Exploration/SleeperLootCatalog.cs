using System.Collections.Frozen;
using System.Text.Json;
using Eden.Data.Catalog.Exploration;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Exploration;

namespace Eden.World.Exploration;

internal static class SleeperLootCatalog
{
    private static readonly Lazy<FrozenDictionary<int, IReadOnlyList<NpcLootDrop>>> s_drops = new(Load);

    private static readonly IReadOnlyList<NpcLootDrop> s_avenger = [new((int)SleeperBlueLootType.SleeperDroneAiNexus, 10)];
    private static readonly IReadOnlyList<NpcLootDrop> s_recon = [new((int)SleeperBlueLootType.SleeperDroneAiNexus, 20)];

    // CCP 23.01 values Avengers at 50 million ISK. Recon returns 100 million ISK.
    internal static IReadOnlyList<NpcLootDrop>? Drops(int typeId) =>
        typeId switch
        {
            SleeperEscalationRules.Avenger => s_avenger,
            SleeperEscalationRules.Recon => s_recon,
            _ => s_drops.Value.GetValueOrDefault(typeId),
        };

    private static FrozenDictionary<int, IReadOnlyList<NpcLootDrop>> Load()
    {
        using var stream = typeof(SleeperLootDefinitions).Assembly.GetManifestResourceStream("Eden.Data.SleeperLoot.json")!;
        var file = JsonSerializer.Deserialize<SleeperLootDefinitions>(stream, JsonSerializerOptions.Web)!;
        return file.Npcs.ToFrozenDictionary(n => n.TypeId, n => n.Drops);
    }
}
