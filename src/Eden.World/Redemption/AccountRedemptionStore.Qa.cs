using System.Globalization;
using Eden.Data.Catalog;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Redemption;
using Eden.Gameplay.Skills;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Docking;

namespace Eden.World.Redemption;

internal sealed partial class AccountRedemptionStore
{
    private static QaRedeemOptions CheckQaReward(CatalogDbContext catalog, RedeemGrant grant, QaRedeemOptions options, bool expert)
    {
        if (catalog.FittingType(grant.TypeId) is not { } type)
        {
            throw new InvalidDataException("Choose a reward from the installed catalog.");
        }
        bool automatic =
            expert
            || SkillPointRewards.Amount(grant.TypeId) > 0
            || CurrencyRewardRules.Kind(grant.TypeId).HasValue
            || grant.TypeId == AccountEntitlementRules.AccountBoundTrainingCertificateType;
        if (!automatic && catalog.Read(CatalogData.Client.Types, (long)grant.TypeId)?.Published != 1)
        {
            throw new InvalidDataException("Choose a published reward from the installed catalog.");
        }
        if (options.Soulbound && !automatic)
        {
            bool skin = PilotShipSkinLicenseStore.IsPublishedShipLicense(catalog, grant.TypeId);
            bool booster = PilotBoosterStore.IsPublishedBooster(catalog, grant.TypeId);
            if (grant.Quantity != 1 || !skin && !booster)
            {
                throw new InvalidDataException("Choose an automatic reward, a single ship SKIN license, or a single supported booster.");
            }
            if (booster)
            {
                PilotBoosterStore.CheckRedeemable(catalog, grant.TypeId);
            }
        }
        if (type.CategoryId == (int)InventoryCategory.Blueprint)
        {
            var blueprint = options.Blueprint ?? new(-1, 0, 0);
            CheckBlueprint(catalog, grant.TypeId, blueprint);
            if (blueprint is not { Runs: -1, MaterialEfficiency: 0, TimeEfficiency: 0 } && grant.Quantity != 1)
            {
                throw new InvalidDataException("Redeem researched blueprints and blueprint copies individually.");
            }
            return options with { Blueprint = blueprint };
        }
        if (options.Blueprint is not null)
        {
            throw new InvalidDataException("Blueprint attributes require a blueprint reward.");
        }
        return options;
    }

    private static void CheckBlueprint(CatalogDbContext catalog, int typeId, RedeemBlueprint blueprint)
    {
        if (
            catalog.FittingType(typeId)?.CategoryId != (int)InventoryCategory.Blueprint
            || catalog.Read(CatalogData.Client.Blueprints, typeId.ToString(CultureInfo.InvariantCulture))
                is not { MaxProductionLimit: > 0 } definition
            || blueprint.Runs > definition.MaxProductionLimit
        )
        {
            throw new InvalidDataException("Choose an installed blueprint and a valid licensed run count.");
        }
    }
}
