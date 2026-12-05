using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Structures;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Economy;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Structures;
using Ammo = Eden.Gameplay.Capsuleers.CapsuleerAmmunitionSupplyRules;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    internal sealed record FactoryStagingPlan(SavedStructure Structure, CapsuleerFactoryCargo[] Load);

    private sealed record StructureProduction(
        ManufacturingRecipeDefinition Recipe,
        OwnedItem Blueprint,
        int Runs,
        IReadOnlyDictionary<int, int> Materials,
        CapsuleerFactoryCargo[] Load,
        double CostMultiplier
    );

    internal static bool CanDockAtFactory(WorldAction world, CatalogDbContext catalog, DockedPilot pilot, SavedStructure structure) =>
        structure.SystemId == pilot.SystemId
        && StructureRules.CanDock(StructureCatalog.Require(catalog, structure.TypeId), structure.State, pilot.ShipGroupId)
        && PilotStructureStore.Access(world, structure, pilot.PilotId);

    internal FactoryStagingPlan? PlanFactoryStaging(EconomyTransaction world, CatalogDbContext catalog, DockedPilot pilot, long now)
    {
        if (pilot.StationId == 0 || Employer(world, pilot.PilotId, pilot.CorpId) is null)
        {
            return null;
        }
        var candidates = world
            .Filter<SavedStructure>(structure => structure.SystemId == pilot.SystemId && structure.State != StructureState.Destroyed)
            .AsEnumerable()
            .Where(structure => CanDockAtFactory(world, catalog, pilot, structure))
            .OrderByDescending(structure => structure.CorporationId == pilot.CorpId)
            .ThenBy(structure => structure.Id)
            .ToArray();
        if (candidates.Length == 0)
        {
            return null;
        }
        PilotStructureStore.Advance(world, catalog, now, pilot.SystemId);
        var pending = InstalledFactoryJobs(world, pilot.PilotId).ToArray();
        var origin = Hangar(world, pilot.PilotId, pilot.StationId);
        foreach (var structure in candidates.Where(structure => CanDockAtFactory(world, catalog, pilot, structure)))
        {
            if (pending.Length > 0)
            {
                if (pending.Any(job => job.StationId == structure.Id && CanCompleteFactoryJob(world, catalog, pilot, structure, job)))
                {
                    return new(structure, []);
                }
                continue;
            }
            var reaction = PlanMoonReaction(world, catalog, pilot, structure, origin, now);
            var cargo = reaction?.Load ?? PlanStructureProduction(world, catalog, pilot, structure, origin)?.Load;
            if (cargo is null)
            {
                continue;
            }
            double capacity = PilotInventoryStore.HoldCapacity(world, catalog, pilot.PilotId, pilot.ShipId, (int)InventoryFlag.Cargo);
            double used = InventoryPersistence.UsedVolume(world, catalog, pilot.PilotId, pilot.ShipId, (int)InventoryFlag.Cargo);
            double load = cargo.Sum(stack =>
            {
                var item = origin.Single(item => item.Id == stack.ItemId);
                return (item.VolumeOverride ?? PilotInventoryStore.Volume(catalog, item.TypeId, item.Singleton)) * stack.Quantity;
            });
            if (load <= capacity - used)
            {
                return new(structure, cargo);
            }
            if (reaction?.Assigned == true)
            {
                double free = capacity - used;
                List<CapsuleerFactoryCargo> partial = [];
                foreach (var stack in cargo)
                {
                    var item = origin.Single(item => item.Id == stack.ItemId);
                    double volume = item.VolumeOverride ?? PilotInventoryStore.Volume(catalog, item.TypeId, item.Singleton);
                    int units = volume > 0 ? (int)Math.Clamp(Math.Floor(free / volume), 0, stack.Quantity) : stack.Quantity;
                    if (units > 0)
                    {
                        partial.Add(stack with { Quantity = units });
                        free -= units * volume;
                    }
                }
                if (partial.Count > 0)
                {
                    return new(structure, partial.ToArray());
                }
            }
        }
        return null;
    }

    private static bool CanMake(WorldAction world, CatalogDbContext catalog, DockedPilot pilot, SavedStructure structure, int product) =>
        StructureIndustry.CanUse(world, catalog, structure, pilot.PilotId, IndustryActivity.Manufacturing, product);

    private static bool CanCompleteFactoryJob(
        WorldAction world,
        CatalogDbContext catalog,
        DockedPilot pilot,
        SavedStructure structure,
        IndustryJob job
    ) =>
        job.Activity == IndustryActivity.Manufacturing && CanMake(world, catalog, pilot, structure, job.ProductTypeId)
        || job.Activity == IndustryActivity.Reaction
            && ReactionCatalog.Recipes(catalog).TryGetValue(job.BlueprintTypeId, out var recipe)
            && CanRunReaction(world, catalog, pilot, structure, recipe.Service);

    internal static bool FactoryDeliveryReady(WorldAction world, CatalogDbContext catalog, DockedPilot pilot, long id, long now) =>
        world.Set<SavedStructure>().Find(id) is { } structure
        && world
            .Filter<IndustryJob>(job => job.PilotId == pilot.PilotId)
            .AsEnumerable()
            .Any(job =>
                job.StationId == id
                && job.OutputCorporationId.HasValue
                && job.Status == IndustryJobStatus.Installed
                && PilotIndustryStore.Ready(world, job, now)
                && CanDockAtFactory(world, catalog, pilot, structure)
                && CanCompleteFactoryJob(world, catalog, pilot, structure, job)
            );

    private static StructureProduction? PlanStructureProduction(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot pilot,
        SavedStructure structure,
        OwnedItem[] origin
    )
    {
        var recipes = ManufacturingCatalog.Recipes(catalog);
        var local = Hangar(world, pilot.PilotId, structure.Id);
        double security = ManufacturingCatalog.Security(catalog, pilot.SystemId);
        var facility = IndustryStation.From(PilotStructureStore.Snapshot(world, catalog, structure));
        foreach (var blueprint in local.Concat(origin))
        {
            if (!recipes.TryGetValue(blueprint.TypeId, out var recipe))
            {
                continue;
            }
            int runs = FactoryRuns(recipe.ProductTypeId, world.Settings.Capsuleers.IndustryRoutine);
            if (
                runs == 0
                || blueprint.BlueprintRuns >= 0 && blueprint.BlueprintRuns < runs
                || local.Any(item => item.TypeId == recipe.ProductTypeId)
                || PilotIndustryStore.IsInstalled(world, blueprint.Id)
                || !ManufacturingCatalog.Allowed(catalog, recipe.ProductTypeId, security)
                || !CanMake(world, catalog, pilot, structure, recipe.ProductTypeId)
                || recipe.Skills.Any(skill =>
                    PilotSkillReader.Level(world, catalog, pilot.PilotId, skill.TypeId) < skill.Level
                    && (
                        skill != s_industryQualification
                        || catalog.FittingAttributes(skill.TypeId).GetValueOrDefault(DogmaAttributeId.SkillTimeConstant) <= 0
                    )
                )
            )
            {
                continue;
            }
            var multipliers = IndustryFacilityCatalog.ForProduct(catalog, facility, IndustryActivity.Manufacturing, recipe.ProductTypeId);
            var materials = IndustryMaterials.Calculate(recipe.Materials, runs, blueprint.MaterialEfficiency, multipliers.Material);
            if (FactoryCargo(structure.Id, blueprint, materials, local, origin) is { } load)
            {
                return new(recipe, blueprint, runs, materials, load, multipliers.Cost);
            }
        }
        return null;
    }

    private static CapsuleerFactoryCargo[]? FactoryCargo(
        long facility,
        OwnedItem blueprint,
        IReadOnlyDictionary<int, int> materials,
        OwnedItem[] local,
        OwnedItem[] origin
    )
    {
        List<CapsuleerFactoryCargo> load = [];
        if (blueprint.LocationId != facility)
        {
            load.Add(new(blueprint.Id, 1));
        }
        foreach (var material in materials)
        {
            long missing = material.Value - local.Where(item => item.TypeId == material.Key).Sum(item => (long)item.Quantity);
            foreach (var item in origin.Where(item => item.TypeId == material.Key && !item.Singleton))
            {
                if (missing <= 0)
                {
                    break;
                }
                int quantity = (int)Math.Min(item.Quantity, missing);
                load.Add(new(item.Id, quantity));
                missing -= quantity;
            }
            if (missing > 0)
            {
                return null;
            }
        }
        return load.ToArray();
    }

    private static int FactoryRuns(int product, CapsuleerIndustryRoutinePolicy policy) =>
        product == Ammo.ChargeType
            ? policy.AmmunitionProduction
                ? policy.AmmunitionProductionRuns
                : 0
            : !policy.DemandManufacturing
                ? 0
                : product == CapsuleerMinerTwoRules.Module
                    ? policy.MaximumProductionRuns
                    : CapsuleerReplacementRules.MerlinParts.Any(part => part.TypeId == product)
                        ? 1
                        : 0;

    private void ProduceAtStructure(EconomyTransaction world, CatalogDbContext catalog, DockedPilot pilot, long now)
    {
        PilotStructureStore.Advance(world, catalog, now, pilot.SystemId);
        if (
            world.Set<SavedStructure>().Find(pilot.DockedLocationId) is not { } structure
            || !CanDockAtFactory(world, catalog, pilot, structure)
            || Employer(world, pilot.PilotId, pilot.CorpId) is not { } corporation
        )
        {
            return;
        }
        var running = InstalledFactoryJobs(world, pilot.PilotId).ToArray();
        foreach (var job in running.Where(job => job.StationId == structure.Id))
        {
            if (PilotIndustryStore.Ready(world, job, now) && CanCompleteFactoryJob(world, catalog, pilot, structure, job))
            {
                industry.Finish(world, catalog, pilot.PilotId, job.Id, pilot.SystemId, cancel: false);
            }
        }
        if (
            running.Any(job => job.Status == IndustryJobStatus.Installed)
            || TryRunMoonReaction(world, catalog, pilot, corporation, structure, now)
            || PlanStructureProduction(world, catalog, pilot, structure, []) is not { } batch
        )
        {
            return;
        }
        var product = catalog.Definitions.Items[batch.Recipe.ProductTypeId];
        var service = StructureIndustryRules.Required(IndustryActivity.Manufacturing, product.CategoryId, product.GroupId);
        if (UpwellIndustryFees.Rate(world, structure, pilot.PilotId, service) is not decimal tax)
        {
            return;
        }
        var charge = EconomicStore.Manufacturing(
            world,
            pilot.PilotId,
            pilot.SystemId,
            IndustryMaterials.Calculate(batch.Recipe.Materials, batch.Runs),
            now,
            ManufacturingCatalog.Security(catalog, pilot.SystemId),
            batch.CostMultiplier,
            tax
        );
        if (!Fund(world, corporation, pilot.PilotId, charge.TotalCents, now))
        {
            return;
        }
        foreach (var skill in batch.Recipe.Skills.Where(skill => skill == s_industryQualification))
        {
            Qualify(world, catalog, pilot.PilotId, skill);
        }
        industry.InstallManufacturing(
            world,
            catalog,
            pilot.PilotId,
            new(batch.Blueprint.Id, batch.Blueprint.TypeId, structure.Id, batch.Runs, batch.Recipe.ProductTypeId, 0, batch.Materials),
            corporation.Id,
            stockOperatorHangar: true
        );
    }
}
