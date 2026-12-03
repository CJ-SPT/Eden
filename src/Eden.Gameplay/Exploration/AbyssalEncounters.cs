using Eden.Gameplay.Combat;

namespace Eden.Gameplay.Exploration;

public enum AbyssalEncounterFamily
{
    DroneSwarm,
    DroneBattlecruisers,
    DroneOvermind,
    TriglavianGang,
    TriglavianDroneFleet,
    TriglavianDroneSwarm,
    TriglavianBattlecruisers,
    TriglavianBattleships,
    TriglavianLogistics,
    TriglavianLogisticsDrones,
    Sleepers,
    SleeperBattleship,
    SeekersAndSleepers,
    DriftersAndSeekers,
    DriftersAndSleepers,
    DrifterFleet,
    DrifterBattleship,
    Sansha,
    ConcordAndEdencom,
    AngelCartel,
}

public readonly record struct AbyssalOpponent(int TypeId, int FactionId);

public sealed record AbyssalEncounter(AbyssalEncounterFamily Family, IReadOnlyList<AbyssalOpponent> Opponents);

public static class AbyssalEncounters
{
    public const int RogueDrones = 500025;
    public const int Drifters = 500024;
    public const int Triglavians = 500026;
    public const int Edencom = 500027;
    public const int Sansha = 500019;
    public const int Angels = 500011;
    public const int MaxHostiles = 9;
    public const int AbyssalShipGroup = 1982;
    public const int AbyssalDroneGroup = 1997;
    public const NpcRole HostileRole = NpcRole.Pirate;

    // The pinned client supplies each hull identity and dogma profile. Eden authors the formations and tier weights.
    private static readonly Formation[] s_formations =
    [
        new(AbyssalEncounterFamily.DroneSwarm, 0, RogueDrones, [47847, 47848, 47849, 47855], [47851, 47852, 47854, 47856, 47857]),
        new(AbyssalEncounterFamily.DroneBattlecruisers, 1, RogueDrones, [48262, 48263, 48264, 48265], [47847, 47848, 47849, 47854]),
        new(AbyssalEncounterFamily.DroneOvermind, 1, RogueDrones, [], [47847, 47848, 47849, 47851, 47852, 47855]),
        new(AbyssalEncounterFamily.TriglavianGang, 0, Triglavians, [48092, 48090, 48088], [48086, 48087, 48089, 48091]),
        new(AbyssalEncounterFamily.TriglavianDroneFleet, 0, Triglavians, [48256, 48257], [48255, 48258, 48259, 48260, 48261]),
        new(AbyssalEncounterFamily.TriglavianDroneSwarm, 0, Triglavians, [48092, 48088], [47847, 47849, 48089, 48090]),
        new(AbyssalEncounterFamily.TriglavianBattlecruisers, 1, Triglavians, [56160, 56161], [56150, 56151, 56152, 48092]),
        new(AbyssalEncounterFamily.TriglavianBattleships, 1, Triglavians, [48122, 48124, 48125], [48088, 48090, 48092, 48091]),
        new(AbyssalEncounterFamily.TriglavianLogistics, 1, Triglavians, [56150, 56152], [56159, 56151, 56152, 48092]),
        new(AbyssalEncounterFamily.TriglavianLogisticsDrones, 2, Triglavians, [48255, 48256], [56159, 48257, 48258, 48259]),
        new(AbyssalEncounterFamily.Sleepers, 0, Drifters, [48241, 48245], [48246, 48247, 48248, 48249, 48251]),
        new(AbyssalEncounterFamily.SleeperBattleship, 1, Drifters, [48252], [48241, 48245, 48246, 48247, 48251]),
        new(AbyssalEncounterFamily.SeekersAndSleepers, 0, Drifters, [48241, 48234], [48235, 48237, 48239, 48240, 48246]),
        new(
            AbyssalEncounterFamily.DriftersAndSeekers,
            1,
            Drifters,
            [47958, 47959, 47960],
            [48234, 48235, 48236, 48237, 48238, 48239, 48240]
        ),
        new(AbyssalEncounterFamily.DriftersAndSleepers, 1, Drifters, [47958, 47959, 47960], [48248, 48249, 48250, 48251]),
        new(AbyssalEncounterFamily.DrifterFleet, 1, Drifters, [47958, 47959, 47960], [47958, 47959, 47960, 48234, 48237]),
        new(AbyssalEncounterFamily.DrifterBattleship, 1, Drifters, [47953], [48234, 48235, 48237, 48238, 48240]),
        new(AbyssalEncounterFamily.Sansha, 0, Sansha, [56138], [56148, 56162, 56163, 56164, 56165, 56166, 56167, 56168]),
        new(
            AbyssalEncounterFamily.ConcordAndEdencom,
            0,
            Edencom,
            [56170, 56172, 56188],
            [56171, 56173, 56174, 56175, 56189, 56176, 56177, 56178, 56200]
        ),
        new(AbyssalEncounterFamily.AngelCartel, 0, Angels, [56346, 56348, 56349], [56350, 56351, 56352, 56295, 56315, 56316, 56347]),
    ];

    private static readonly Formation[][] s_eligible = Enumerable
        .Range(0, AbyssalRules.RoomCount)
        .Select(tier => s_formations.Where(formation => formation.MinimumTier <= tier).ToArray())
        .ToArray();

    public static IEnumerable<int> Types =>
        s_formations
            .SelectMany(formation => formation.Leaders.Concat(formation.Escorts))
            .Concat(Enumerable.Range(1, 6).Select(AbyssalContent.Overmind))
            .Distinct();

    public static AbyssalEncounter Read(int tier, AbyssalWeather weather, int room, int seed)
    {
        var eligible = s_eligible[Math.Min(tier, s_eligible.Length - 1)];
        // A run starts at a seeded formation and visits distinct families in its later rooms.
        int start = (int)(AbyssalContent.Roll(seed, tier, weather, 0, 3) % (uint)eligible.Length);
        var formation = eligible[(start + room * 7) % eligible.Length];
        return Plan(formation, tier, weather, room, seed);
    }

    internal static IReadOnlyList<AbyssalEncounter> Sample(AbyssalEncounterFamily family, int tier, int repetitions)
    {
        var formation = s_formations.Single(candidate => candidate.Family == family);
        if (tier < formation.MinimumTier)
        {
            throw new InvalidDataException("This Abyssal formation is unavailable at the requested tier.");
        }
        // A fixed stream lets QA compare repeated reports without creating or advancing a run.
        return Enumerable.Range(1, repetitions).Select(seed => Plan(formation, tier, AbyssalWeather.Electrical, 0, seed)).ToArray();
    }

    private static AbyssalEncounter Plan(Formation formation, int tier, AbyssalWeather weather, int room, int seed)
    {
        int count = Math.Min(MaxHostiles, 1 + tier + (int)(AbyssalContent.Roll(seed, tier, weather, room, 4) % 2));
        AbyssalOpponent[] opponents = new AbyssalOpponent[count];
        opponents[0] =
            formation.Family == AbyssalEncounterFamily.DroneOvermind
                ? new(AbyssalContent.Overmind(tier), RogueDrones)
                : Pick(formation.Leaders, 0);

        for (int slot = 1; slot < count; slot++)
        {
            // Increase the variety of support hulls available in the strongest pockets.
            int variety = Math.Min(formation.Escorts.Length, 3 + tier);
            opponents[slot] = Pick(formation.Escorts.AsSpan(0, variety), slot);
        }

        return new(formation.Family, opponents);

        AbyssalOpponent Pick(ReadOnlySpan<int> types, int slot)
        {
            int type = types[(int)(AbyssalContent.Roll(seed, tier, weather, room, 5 + slot) % (uint)types.Length)];
            return new(type, type is >= 47847 and <= 47860 ? RogueDrones : formation.FactionId);
        }
    }

    private sealed record Formation(AbyssalEncounterFamily Family, int MinimumTier, int FactionId, int[] Leaders, int[] Escorts);
}
