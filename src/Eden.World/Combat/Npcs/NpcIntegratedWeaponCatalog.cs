using Eden.Data.Catalog;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.World.Catalog;
using Eden.World.Exploration;
using Eden.World.Fittings;

namespace Eden.World.Combat.Npcs;

internal static class NpcIntegratedWeaponCatalog
{
    // Build 3662168 NPC gfxTurretID (245) bindings and their hosted hulls.
    internal const int LuxKontos = 34580;
    internal const int LuxXiphos = 47446;
    internal const int LuxBallistra = 88348;
    internal const int LuxKopis = 88349;

    private const int DrifterFootholdBattleship = 47953;
    private const int DrifterEntanglementCruiser = 47958;
    internal const int StrategosDreadnought = 88154;
    internal const int KobalosFrigate = 88258;
    private const int EntityCategory = 11;

    internal static bool IsIntegratedWeapon(int weaponTypeId) => weaponTypeId is LuxKontos or LuxXiphos or LuxBallistra or LuxKopis;

    internal static bool IsDrifterHiveHost(int typeId) => HiveWeapon(typeId).HasValue;

    internal static bool HasOperationalHost(CatalogDbContext catalog, int weaponTypeId) =>
        weaponTypeId switch
        {
            LuxKontos => HasAbyssalHost(catalog, DrifterFootholdBattleship, weaponTypeId),
            LuxXiphos => HasAbyssalHost(catalog, DrifterEntanglementCruiser, weaponTypeId),
            LuxBallistra or LuxKopis => AgencyActivityCatalog
                .Read(catalog)
                .Placements.Any(place =>
                    place.Profile.Slot == AgencyActivitySlot.DrifterHive
                    && place
                        .Profile.Encounter.Waves.SelectMany(wave => wave.Groups)
                        .SelectMany(group => group.Types)
                        .Any(type => HiveWeapon(type) == weaponTypeId)
                ),
            _ => false,
        };

    internal static bool HasHiveWeapon(CatalogDbContext catalog, int typeId) =>
        HiveWeapon(typeId) is int weaponTypeId && HasWeapon(catalog, typeId, weaponTypeId);

    private static int? HiveWeapon(int typeId) =>
        typeId switch
        {
            StrategosDreadnought => LuxBallistra,
            KobalosFrigate => LuxKopis,
            _ => null,
        };

    private static bool HasAbyssalHost(CatalogDbContext catalog, int typeId, int weaponTypeId) =>
        AbyssalEncounters.Types.Contains(typeId) && HasWeapon(catalog, typeId, weaponTypeId);

    private static bool HasWeapon(CatalogDbContext catalog, int typeId, int weaponTypeId)
    {
        if (
            catalog.FittingType(weaponTypeId)?.GroupId != CombatDefinitions.EnergyWeaponGroup
            || catalog.Read(CatalogData.Client.Types, (long)weaponTypeId)?.GraphicID is not > 0
            || catalog.FittingType(typeId)?.CategoryId != EntityCategory
            || !FittingCatalog.Effects(catalog, typeId).Contains(DogmaEffect.LaserFired)
        )
        {
            return false;
        }
        var attributes = NpcProfileCatalog.ReadAttributes(catalog, typeId);
        return attributes.GetValueOrDefault(DogmaAttributeId.EntityTurretType) == weaponTypeId
            && attributes.GetValueOrDefault(DogmaAttributeId.EntityAttackRange) > 0
            && NpcPopulationRules.HasDirectWeapon(attributes)
            && ShipHealth.DefenseFrom(attributes).Structure > 0
            && attributes.Values.All(double.IsFinite);
    }
}
