using System.Globalization;

namespace Eden.Gameplay.Exploration;

public static class ScannerTargetIds
{
    private const int AlphabetSize = 26;
    private const int Prefixes = AlphabetSize * AlphabetSize * AlphabetSize;
    private const int Suffixes = 1000;
    public const long ExplorationSequenceOffset = 8_000_000;
    public const long MiningSequenceOffset = 12_000_000;
    private const long ResourceWarsSequence = 16_499_999;
    private const long MissionSequenceOffset = 16_500_000;

    public static string ResourceWars { get; } = FromSequence(ResourceWarsSequence);

    public static string FromCombatSequence(long sequence)
    {
        if (sequence >= ExplorationSequenceOffset)
        {
            throw new InvalidDataException("The combat scanner identifier range is exhausted.");
        }
        return FromSequence(sequence);
    }

    public static string FromExplorationSequence(long sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        if (sequence >= MiningSequenceOffset - ExplorationSequenceOffset)
        {
            throw new InvalidDataException("The exploration scanner identifier range is exhausted.");
        }
        return FromSequence(checked(ExplorationSequenceOffset + sequence));
    }

    public static string FromMiningSequence(long sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        if (sequence >= ResourceWarsSequence - MiningSequenceOffset)
        {
            throw new InvalidDataException("The mining scanner identifier range is exhausted.");
        }
        return FromSequence(checked(MiningSequenceOffset + sequence));
    }

    public static string FromMissionSequence(long sequence) => FromSequence(checked(MissionSequenceOffset + sequence));

    // Native scan rows have a narrow ID column. Vary the letters first so
    // adjacent sites remain distinguishable even when its last digit is clipped.
    public static string FromSequence(long sequence)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(sequence);
        if (sequence >= Prefixes * Suffixes)
        {
            throw new InvalidDataException("The scanner target identifier space is exhausted.");
        }
        int prefix = (int)(sequence % Prefixes);
        int cycle = (int)(sequence / Prefixes);
        int suffix = cycle % 10 * 100 + cycle / 10 % 10 * 10 + cycle / 100;
        return string.Concat(
            (char)('A' + prefix % AlphabetSize),
            (char)('A' + prefix / AlphabetSize % AlphabetSize),
            (char)('A' + prefix / (AlphabetSize * AlphabetSize)),
            "-",
            suffix.ToString("000", CultureInfo.InvariantCulture)
        );
    }
}
