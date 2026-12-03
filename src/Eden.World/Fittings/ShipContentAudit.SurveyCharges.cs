using Eden.Data.Catalog;
using Eden.Gameplay.Content;
using Eden.Gameplay.Exploration;
using Eden.Gameplay.Inventory;
using Eden.World.Ammunition;
using Eden.World.Catalog;
using Eden.World.Exploration;

namespace Eden.World.Fittings;

internal static partial class ShipContentAudit
{
    // Build 3662168 declares torpedo deployment for a moon survey probe's client effect.
    private const DogmaEffect SurveyDeploymentEffect = (DogmaEffect)127;

    private static bool SurveyCharge(
        CatalogDbContext catalog,
        ItemType type,
        ShipContentMilestone milestone,
        List<ContentCapabilityCheck> checks
    )
    {
        bool admitted = AmmunitionCatalog.Supported(catalog, type.Id, type.GroupId);
        checks.Add(new(ContentOperation.ChargeLoading, admitted, milestone, "AmmunitionCatalog validates the moon survey flight profile."));

        bool operational =
            admitted
            && FittingCatalog.DefaultEffect(catalog, type.Id) == SurveyDeploymentEffect
            && PassiveCatalog.Effects(catalog, type.Id)
                is [{ EffectID: (int)SurveyDeploymentEffect, EffectCategory: (int)PassiveEffectPhase.Active } effect]
            && (effect.ModifierInfo ?? []).Length == 0
            && catalog.Definitions.Items.Values.Any(launcher =>
                launcher.GroupId == ProbeScanRules.SurveyLauncherGroup
                && ProbeCatalog.Launcher(catalog, launcher.Id, launcher.GroupId)
                && FittingCatalog.Definition(catalog, launcher.Id) is { Rack: ModuleRack.High }
                && PilotAmmunitionStore.CompatibleCharge(catalog, launcher.Id, type.Id)
            );
        checks.Add(
            new(
                ContentOperation.Operation,
                operational,
                milestone,
                "A compatible survey launcher spends a loaded probe and returns the first-hit result at its catalog-driven deadline."
            )
        );
        return admitted;
    }
}
