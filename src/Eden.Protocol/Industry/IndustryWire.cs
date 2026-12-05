using Eden.Gameplay.Corporations;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Structures;
using Eden.Protocol.Docking;
using Eden.Protocol.Serialization;

namespace Eden.Protocol.Industry;

internal static class IndustryWire
{
    private static BlueInstance KeyVal(Dictionary<string, object?> values) => new("utillib.KeyVal", values);

    internal static object Facility(IndustryFacility facility, IReadOnlyList<int> products, IReadOnlyList<int> scienceCategories) =>
        new Dictionary<string, object?>
        {
            ["facilityID"] = facility.Id,
            ["typeID"] = facility.TypeId,
            ["ownerID"] = facility.OwnerId,
            ["solarSystemID"] = facility.SystemId,
            ["online"] = facility.Online,
            ["tax"] = facility.ServiceAccess is null ? facility.Tax : null,
            ["sccTaxModifier"] = 1d,
            ["serviceAccess"] =
                facility.ServiceAccess?.ToDictionary(entry => (long)entry.Key, entry => (object?)entry.Value)
                ?? new Dictionary<long, object?>(),
            ["rigModifiers"] = facility
                .Modifiers.Where(modifier => modifier.RigTypeId.HasValue && Supports(facility, modifier.Activity))
                .GroupBy(modifier => modifier.RigTypeId!.Value)
                .ToDictionary(
                    group => (long)group.Key,
                    group => (object?)group.Select(modifier => (long)modifier.Activity).Distinct().Order().Cast<object?>().ToList()
                ),
            ["globalModifiers"] = new Dictionary<string, object?>
            {
                ["faction"] = 1d,
                ["system"] = IndustryDefinitions.Activities.ToDictionary(
                    a => (long)a,
                    a => (object?)(facility.ActivityCostIndices?.GetValueOrDefault(a) ?? facility.CostIndex)
                ),
            },
            ["activities"] = IndustryDefinitions
                .Activities.Where(a => Supports(facility, a))
                .ToDictionary(
                    a => (long)a,
                    a =>
                        (object?)
                            new object?[]
                            {
                                Modifiers(facility, a, IndustryModifierKind.Time),
                                Modifiers(facility, a, IndustryModifierKind.Material),
                                Modifiers(facility, a, IndustryModifierKind.Cost),
                                a is IndustryActivity.Manufacturing or IndustryActivity.Reaction
                                    ? new List<object?>()
                                    : scienceCategories.Cast<object?>().ToList(),
                                new List<object?>(),
                                a switch
                                {
                                    IndustryActivity.Manufacturing => products.Cast<object?>().ToList(),
                                    IndustryActivity.Reaction => facility.ReactionProducts!.Cast<object?>().ToList(),
                                    _ => new List<object?>(),
                                },
                            }
                ),
        };

    private static bool Supports(IndustryFacility facility, IndustryActivity activity) =>
        activity switch
        {
            IndustryActivity.Manufacturing => facility.Manufacturing,
            IndustryActivity.Reaction => facility.ReactionProducts is { Count: > 0 },
            _ => facility.Laboratory,
        };

    // industryCommon.Facility consumes (multiplier, category, group, type, reference).
    private static List<object?> Modifiers(IndustryFacility facility, IndustryActivity activity, IndustryModifierKind kind)
    {
        var modifiers = facility
            .Modifiers.Where(modifier => modifier.Activity == activity && modifier.Kind == kind)
            .Select(modifier =>
                (object?)new object?[] { modifier.Multiplier, modifier.CategoryId, modifier.GroupId, null, (long)modifier.Reference }
            )
            .ToList();
        // industryCommon skips 0 and 1 in globalModifiers.system. The gauge reads the system modifier's amount.
        if (
            kind == IndustryModifierKind.Cost
            && facility.ActivityCostIndices?.GetValueOrDefault(activity) is double index
            && index is 0d or 1d
        )
        {
            const long systemModifierReference = 4;
            modifiers.Insert(0, new object?[] { index, null, null, null, systemModifierReference });
        }
        return modifiers;
    }

    internal static BlueInstance Blueprint(OwnedBlueprint blueprint)
    {
        var item = blueprint.Item;
        return KeyVal(
            new()
            {
                ["itemID"] = item.Id,
                ["typeID"] = item.TypeId,
                ["ownerID"] = item.OwnerId,
                ["quantity"] = InventoryRow.From(item).Quantity,
                ["timeEfficiency"] = blueprint.TimeEfficiency,
                ["materialEfficiency"] = blueprint.MaterialEfficiency,
                ["runs"] = blueprint.RunsRemaining,
                ["locationID"] = blueprint.LocationId ?? item.LocationId,
                ["locationTypeID"] = blueprint.LocationTypeId ?? blueprint.Facility.TypeId,
                ["locationFlagID"] = blueprint.LocationFlagId ?? item.FlagId,
                ["flagID"] = item.FlagId,
                ["facilityID"] = blueprint.Facility.Id,
                ["solarSystemID"] = blueprint.Facility.SystemId,
                ["jobID"] = blueprint.JobId,
                ["isImpounded"] = false,
            }
        );
    }

    internal static BlueInstance Job(IndustryJobDetails job) =>
        KeyVal(
            new()
            {
                ["jobID"] = job.Id,
                ["ownerID"] = job.OwnerId,
                ["installerID"] = job.PilotId,
                ["blueprintID"] = job.BlueprintId,
                ["blueprintTypeID"] = job.BlueprintTypeId,
                ["blueprintCopy"] = job.BlueprintCopy,
                ["blueprintLocationID"] = job.BlueprintLocationId ?? job.Facility.Id,
                ["blueprintLocationFlagID"] = job.BlueprintFlagId,
                ["facilityID"] = job.Facility.Id,
                ["stationID"] = job.Facility.Id,
                ["solarSystemID"] = job.Facility.SystemId,
                ["activityID"] = (int)job.Activity,
                ["status"] = (int)job.Status,
                ["completedCharacterID"] = job.CompletedAt.HasValue ? job.CompletedBy ?? job.PilotId : null,
                ["startDate"] = job.StartTime,
                ["endDate"] = job.EndTime,
                ["pauseDate"] = job.SuspendedAt,
                ["runs"] = job.Runs,
                ["licensedRuns"] = job.LicensedRuns,
                ["successfulRuns"] = job.SuccessfulRuns,
                ["cost"] = job.CostCents / 100d,
                ["timeInSeconds"] = job.DurationSeconds,
                ["probability"] = job.Probability,
                ["productTypeID"] = job.ProductTypeId,
                ["optionalTypeID"] = job.OptionalTypeId,
                ["optionalTypeID2"] = null,
                ["outputLocationID"] =
                    job.CorporationId.HasValue
                    && job.Facility.Id >= StructureRules.FirstStructureId
                    && CorporationStorageRules.IsDivision(job.OutputFlagId)
                        ? job.Facility.Id
                        : job.OutputLocationId ?? job.Facility.Id,
                // RecreateJob matches the output's location ID and its parent hangar flag.
                ["outputFlagID"] = job.CorporationId.HasValue ? job.OutputLocationFlagId ?? job.OutputFlagId : (int)InventoryFlag.Hangar,
            }
        );

    internal static object Location(IndustryFacility facility, long pilotId) =>
        Location(new IndustryInventoryLocation(facility.Id, facility.TypeId, pilotId, (int)InventoryFlag.Hangar, facility.SystemId));

    internal static object Location(IndustryInventoryLocation location) =>
        new BlueNewObject(
            BlueNewObject.IndustryLocationClass,
            new Dictionary<string, object?>
            {
                ["itemID"] = location.Id,
                ["typeID"] = location.TypeId,
                ["ownerID"] = location.OwnerId,
                ["flagID"] = location.FlagId,
                ["canView"] = true,
                ["canTake"] = location.CanTake,
                ["solarSystemID"] = location.SystemId,
            }
        );
}
