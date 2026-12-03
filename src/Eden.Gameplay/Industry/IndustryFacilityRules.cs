namespace Eden.Gameplay.Industry;

public enum IndustryModifierKind
{
    Time,
    Material,
    Cost,
}

// industryCommon.Facility reference values in pinned build 3662168.
public enum IndustryModifierReference
{
    Rig = 11,
    Hull = 12,
}

public sealed record IndustryFacilityModifier(
    IndustryActivity Activity,
    IndustryModifierKind Kind,
    double Multiplier,
    IndustryModifierReference Reference,
    int? CategoryId = null,
    int? GroupId = null,
    int? RigTypeId = null
);

public static class IndustryFacilityRules
{
    public static double Multiplier(
        IEnumerable<IndustryFacilityModifier> modifiers,
        IndustryActivity activity,
        IndustryModifierKind kind,
        int categoryId,
        int groupId
    ) =>
        modifiers
            .Where(modifier =>
                modifier.Activity == activity
                && modifier.Kind == kind
                && (modifier.CategoryId is null || modifier.CategoryId == categoryId)
                && (modifier.GroupId is null || modifier.GroupId == groupId)
            )
            .Aggregate(1d, (factor, modifier) => factor * modifier.Multiplier);
}
