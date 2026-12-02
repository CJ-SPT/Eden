namespace Eden.Gameplay.Exploration;

public static partial class HackingRules
{
    public const int MaximumBoardWidth = 10;
    public const int MaximumBoardHeight = 9;

    private sealed record BoardProfile(int Width, int Height, int CoreCoherence, int Defenses, int Utilities, int Caches);

    private static readonly BoardProfile[] s_boards =
    [
        new(7, 7, 50, 4, 7, 2),
        new(8, 7, 60, 6, 8, 3),
        new(8, 8, 70, 9, 9, 4),
        new(9, 8, 80, 12, 8, 5),
        new(9, 9, 90, 15, 8, 6),
        new(MaximumBoardWidth, MaximumBoardHeight, 110, 19, 8, 6),
    ];

    private static readonly HackingSubsystem[][] s_defenses =
    [
        [HackingSubsystem.Antivirus, HackingSubsystem.Firewall],
        [HackingSubsystem.Antivirus, HackingSubsystem.Firewall],
        [HackingSubsystem.Antivirus, HackingSubsystem.Firewall],
        [HackingSubsystem.Antivirus, HackingSubsystem.Firewall, HackingSubsystem.Restoration],
        [HackingSubsystem.Antivirus, HackingSubsystem.Firewall, HackingSubsystem.Restoration, HackingSubsystem.Suppressor],
        [
            HackingSubsystem.Antivirus,
            HackingSubsystem.Firewall,
            HackingSubsystem.Restoration,
            HackingSubsystem.Suppressor,
            HackingSubsystem.Disruptor,
        ],
    ];

    private static HackingTile[] GenerateTiles(Random random, int difficulty, bool training)
    {
        var profile = training ? new BoardProfile(8, 8, 20, 0, 1, 0) : s_boards[difficulty];
        List<HackingTile> tiles = [];
        for (int y = 0; y < profile.Height; y++)
        {
            // The full even rows keep areas on each side of the gaps connected in the hex grid.
            int gap = !training && y % 2 == 1 ? random.Next(2, profile.Width - 1) : -1;
            for (int x = 0; x < profile.Width; x++)
            {
                if (x != gap)
                {
                    int index = y * profile.Width + x;
                    tiles.Add(new(index + 2, new(x, y), HackingNode.Segment, HackingSubsystem.None, Hidden: index != 0));
                }
            }
        }

        var coreCandidates = Enumerable.Range(0, tiles.Count).Where(i => tiles[i].Coordinate.X == profile.Width - 1).ToArray();
        int core = coreCandidates[random.Next(coreCandidates.Length)];
        tiles[core] = tiles[core] with
        {
            Type = HackingNode.Core,
            Subtype =
                difficulty < 3 ? HackingSubsystem.LowCore
                : difficulty == 3 ? HackingSubsystem.MediumCore
                : HackingSubsystem.HighCore,
            Coherence = profile.CoreCoherence,
            Strength = training ? 5 : 10,
        };
        if (training)
        {
            tiles[1] = tiles[1] with { Type = HackingNode.UtilityTile, Subtype = HackingSubsystem.SelfRepair };
            return tiles.ToArray();
        }

        var start = tiles[0].Coordinate;
        var slots = Enumerable.Range(1, tiles.Count - 1).Where(i => i != core && !Neighbors(start, tiles[i].Coordinate)).ToArray();
        random.Shuffle(slots.AsSpan());
        var defenses = s_defenses[difficulty];
        int next = 0;
        foreach (int index in slots.Take(profile.Defenses))
        {
            // Reserve one specialist slot on the hardest profile and randomize the remainder.
            var subtype = next == 0 && difficulty == 5 ? HackingSubsystem.Disruptor : defenses[random.Next(Math.Min(4, defenses.Length))];
            tiles[index] = Defense(tiles[index], subtype, difficulty);
            next++;
        }
        foreach (int index in slots.Skip(next).Take(profile.Utilities))
        {
            tiles[index] = tiles[index] with { Type = HackingNode.UtilityTile, Subtype = (HackingSubsystem)random.Next(4) };
        }
        foreach (int index in slots.Skip(next + profile.Utilities).Take(profile.Caches))
        {
            var contents = random.Next(2) == 0 ? (HackingSubsystem)random.Next(4) : defenses[random.Next(defenses.Length)];
            tiles[index] = tiles[index] with { Type = HackingNode.Cache, CacheContents = contents };
        }
        return tiles.ToArray();
    }

    private static HackingTile Defense(HackingTile tile, HackingSubsystem subtype, int difficulty)
    {
        (int coherence, int strength) = subtype switch
        {
            HackingSubsystem.Antivirus => (25 + difficulty * 8, difficulty < 3 ? 30 : 40),
            HackingSubsystem.Firewall => (35 + difficulty * 12, 20),
            HackingSubsystem.Restoration => (50 + difficulty * 7, 10),
            HackingSubsystem.Suppressor => (35 + difficulty * 7, 15),
            HackingSubsystem.Disruptor => (45, 15),
            _ => throw new InvalidDataException("Unknown hacking defense."),
        };
        return tile with { Type = HackingNode.Defense, Subtype = subtype, Coherence = coherence, Strength = strength };
    }
}
