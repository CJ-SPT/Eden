using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;

namespace Eden.Gameplay.Repair;

public static class ReactiveArmorHardenerRules
{
    public static DamageVector Resonances(IReadOnlyDictionary<DogmaAttributeId, double> attributes) =>
        new(
            attributes.GetValueOrDefault(DogmaAttributeId.ArmorEmResonance),
            attributes.GetValueOrDefault(DogmaAttributeId.ArmorExplosiveResonance),
            attributes.GetValueOrDefault(DogmaAttributeId.ArmorKineticResonance),
            attributes.GetValueOrDefault(DogmaAttributeId.ArmorThermalResonance)
        );

    public static IEnumerable<(DogmaAttributeId Attribute, double Resonance)> Attributes(DamageVector values)
    {
        yield return (DogmaAttributeId.ArmorEmResonance, values.Em);
        yield return (DogmaAttributeId.ArmorExplosiveResonance, values.Explosive);
        yield return (DogmaAttributeId.ArmorKineticResonance, values.Kinetic);
        yield return (DogmaAttributeId.ArmorThermalResonance, values.Thermal);
    }

    public static DamageVector Shift(DamageVector current, DamageVector damage, double percentagePoints)
    {
        if (damage.Total <= 0)
        {
            return current;
        }
        const double MaximumResonance = 1;
        double[] received = [damage.Em, damage.Explosive, damage.Kinetic, damage.Thermal];
        double[] resonance = [current.Em, current.Explosive, current.Kinetic, current.Thermal];
        int[] ranked = Enumerable.Range(0, received.Length).OrderBy(i => received[i]).ToArray();
        // EVE.js and EOS rank the four channels by actual armor damage. A single hit type gets all donated resistance.
        int donors = Math.Max(2, received.Count(value => value <= 0));
        double pool = 0;
        foreach (int channel in ranked.Take(donors))
        {
            double donation = Math.Min(MaximumResonance - resonance[channel], percentagePoints / 100);
            resonance[channel] += donation;
            pool += donation;
        }
        foreach (int channel in ranked.Skip(donors))
        {
            resonance[channel] -= pool / (ranked.Length - donors);
        }
        return new(resonance[0], resonance[1], resonance[2], resonance[3]);
    }
}
