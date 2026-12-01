using System.Globalization;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.World.Catalog;

namespace Eden.World.Fighters;

internal static class FighterSacrificeCatalog
{
    // Build 3662168 assigns ability 38 to Shadow and Standup Shadow, with dogma effect 6554.
    private const int TrueSacrifice = 38;
    private static readonly CatalogDefinition<FighterSacrifice?> s_profiles = new("fighter-sacrifice", Load);

    internal static FighterSacrifice? Read(CatalogDbContext catalog, int type) => catalog.Definition(s_profiles, type);

    private static FighterSacrifice? Load(CatalogDbContext catalog, int type)
    {
        if (
            catalog.Read(CatalogData.Client.Fighterabilitiesbytype, type.ToString(CultureInfo.InvariantCulture))?.AbilitySlot2?.AbilityID
            != TrueSacrifice
        )
        {
            return null;
        }
        var values = catalog.FittingAttributes(type);
        double Value(DogmaAttributeId id) =>
            values.GetValueOrDefault(id, catalog.Read(CatalogData.Client.Dogmaattributes, (long)id)?.DefaultValue ?? 0);
        DamageVector damage = new(
            Value(DogmaAttributeId.FighterSacrificeEmDamage),
            Value(DogmaAttributeId.FighterSacrificeExplosiveDamage),
            Value(DogmaAttributeId.FighterSacrificeKineticDamage),
            Value(DogmaAttributeId.FighterSacrificeThermalDamage)
        );
        double range = Value(DogmaAttributeId.FighterSacrificeRange);
        double duration = Value(DogmaAttributeId.FighterSacrificeDuration);
        int resistance = checked((int)Value(DogmaAttributeId.FighterSacrificeResistanceAttribute));
        if (new[] { damage.Total, range, duration }.Any(value => !double.IsFinite(value) || value <= 0) || resistance <= 0)
        {
            throw new InvalidDataException("Invalid True Sacrifice catalog attributes.");
        }
        return new(damage, range, duration, (DogmaAttributeId)resistance);
    }
}
