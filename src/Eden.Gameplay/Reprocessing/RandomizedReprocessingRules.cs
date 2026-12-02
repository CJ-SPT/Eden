using Eden.Gameplay.Configuration;
using Eden.Gameplay.Economy;

namespace Eden.Gameplay.Reprocessing;

public readonly record struct RandomizedReprocessingMaterial(int TypeId, int Minimum, int Maximum, decimal Price);

public static class RandomizedReprocessingRules
{
    public static ReprocessingQuote Quote(ReprocessingInput input, RandomizedReprocessingMaterial[] materials, decimal tax)
    {
        WorldTuningRules.ValidateRate(input.EfficiencyMultiplier);
        if (
            input.PortionSize <= 0
            || materials.Length == 0
            || materials.Any(m => m.TypeId <= 0 || m.Minimum <= 0 || m.Maximum < m.Minimum || m.Price < 0)
        )
        {
            throw new InvalidDataException("The catalog contains an invalid randomized reprocessing output.");
        }
        var quote = ReprocessingRules.BatchQuote(input);
        foreach (var material in materials)
        {
            // The native inventory quantity is an Int32. Validate the largest possible roll before taking payment.
            double maximum = (double)material.Maximum * quote.Portions * quote.Efficiency;
            if (maximum >= (long)int.MaxValue + 1)
            {
                throw new InvalidDataException("Split the stack before reprocessing.");
            }
        }
        // The pinned catalog's choices have equal probability. The preview charges their expected value.
        double value = (double)(materials.Average(m => ((decimal)m.Minimum + m.Maximum) / 2 * m.Price) * quote.Portions * tax);
        return quote with { Randomized = materials, RandomizedCostCents = EconomicRules.ClientRound(value * quote.Efficiency, 2) };
    }

    public static IReadOnlyList<RecoveredMaterial> Roll(ReprocessingQuote quote)
    {
        if (quote.Randomized.Count == 0)
        {
            return quote.Recoverables;
        }
        var materials = quote.Randomized;
        long[] totals = new long[materials.Count];
        for (int batch = 0; batch < quote.Portions; batch++)
        {
            int choice = Random.Shared.Next(materials.Count);
            var material = materials[choice];
            totals[choice] += Random.Shared.NextInt64(material.Minimum, (long)material.Maximum + 1);
        }
        List<RecoveredMaterial> recovered = [];
        for (int index = 0; index < totals.Length; index++)
        {
            long total = totals[index];
            if (total > 0)
            {
                int quantity = checked((int)Math.Floor(total * quote.Efficiency));
                recovered.Add(new(materials[index].TypeId, quantity, total - quantity));
            }
        }
        return recovered;
    }
}
