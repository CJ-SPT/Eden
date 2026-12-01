using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Drones;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;

namespace Eden.World.Fighters;

internal static class FighterSupportCatalog
{
    private const int SupportRole = 3;

    private enum SupportAbility
    {
        Web = 2,
        WarpDisruption = 10,
        Neutralization = 11,
        Jamming = 12,
    }

    private static readonly CatalogDefinition<SupportAbility?> s_ability = new(
        "fighter-support-ability",
        (catalog, type) =>
            (SupportAbility?)
                catalog
                    .Read(CatalogData.Client.Fighterabilitiesbytype, type.ToString(CultureInfo.InvariantCulture))
                    ?.AbilitySlot0?.AbilityID
    );

    internal static DroneProfile Profile(
        CatalogDbContext catalog,
        CatalogItemDefinition type,
        ClientTypes? source,
        IReadOnlyDictionary<DogmaAttributeId, double> values
    )
    {
        if (
            source?.Published != 1
            || values.GetValueOrDefault(DogmaAttributeId.FighterSquadronRole) != SupportRole
            || type.Mass is not > 0
            || type.Radius is not > 0
            || source.Volume is not > 0
        )
        {
            throw new InvalidDataException("Invalid support fighter catalog data.");
        }
        var support = catalog.Definition(s_ability, type.Id) switch
        {
            SupportAbility.Neutralization => Active(
                UtilityDroneKind.Neutralizing,
                DogmaAttributeId.FighterNeutralizeOptimal,
                DogmaAttributeId.FighterNeutralizeDuration,
                DogmaAttributeId.FighterNeutralizeAmount,
                DogmaAttributeId.FighterNeutralizeFalloff
            ),
            SupportAbility.WarpDisruption => Active(
                UtilityDroneKind.WarpDisrupting,
                DogmaAttributeId.FighterDisruptRange,
                DogmaAttributeId.FighterDisruptDuration,
                DogmaAttributeId.FighterDisruptStrength
            ),
            SupportAbility.Web => Active(
                UtilityDroneKind.Webifying,
                DogmaAttributeId.FighterWebRange,
                DogmaAttributeId.FighterWebDuration,
                DogmaAttributeId.FighterWebStrength,
                DogmaAttributeId.FighterWebFalloff
            ),
            SupportAbility.Jamming => Jam(),
            _ => throw new InvalidDataException("Unsupported support fighter ability."),
        };
        float speed = (float)Positive(DogmaAttributeId.MaxVelocity);
        return new(
            type.Id,
            source.Volume.Value,
            0,
            type.Mass.Value,
            (float)type.Radius.Value,
            (float)Positive(DogmaAttributeId.Agility),
            speed,
            speed,
            Positive(DogmaAttributeId.FighterSquadronOrbitRange),
            support.Range,
            support.Falloff,
            0,
            0,
            support.DurationMilliseconds,
            DamageVector.None,
            ShipHealth.DefenseFrom(values),
            CombatDroneKind.Utility,
            support,
            FighterGroup: type.GroupId
        );

        double Value(DogmaAttributeId id) => values.GetValueOrDefault(id);
        double Positive(DogmaAttributeId id)
        {
            double value = Value(id);
            return double.IsFinite(value) && value > 0 ? value : throw new InvalidDataException("Invalid support fighter dogma attribute.");
        }

        UtilityDroneProfile Active(
            UtilityDroneKind kind,
            DogmaAttributeId range,
            DogmaAttributeId duration,
            DogmaAttributeId amount,
            DogmaAttributeId falloff = default
        ) => new(kind, Positive(range), Positive(duration), Value(amount), EffectMilliseconds: Positive(duration), Falloff: Value(falloff));

        UtilityDroneProfile Jam()
        {
            var duration = Positive(DogmaAttributeId.FighterEcmDuration);
            var optimal = Positive(DogmaAttributeId.FighterEcmOptimal);
            var falloff = Positive(DogmaAttributeId.FighterEcmFalloff);
            NpcEwarPower power = new(
                Jamming: new(
                    Positive(DogmaAttributeId.FighterEcmRadar),
                    Positive(DogmaAttributeId.FighterEcmLadar),
                    Positive(DogmaAttributeId.FighterEcmMagnetometric),
                    Positive(DogmaAttributeId.FighterEcmGravimetric)
                )
            );
            ElectronicWarfareModule module = new(
                0,
                type.Id,
                DogmaEffect.PlayerEcm,
                NpcEwarKind.Jamming,
                duration,
                0,
                optimal,
                falloff,
                power
            );
            return new(UtilityDroneKind.Jamming, optimal, duration, 0, module, duration, Falloff: falloff);
        }
    }
}
