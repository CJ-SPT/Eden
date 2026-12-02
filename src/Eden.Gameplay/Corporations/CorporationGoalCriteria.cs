using System.Collections.Immutable;

namespace Eden.Gameplay.Corporations;

public enum CorporationGoalMatchField
{
    Type,
    Group,
    ShipClass,
    System,
    Constellation,
    Region,
    Location,
    Office,
    Target,
    Character,
    Corporation,
    Alliance,
    Faction,
    Variant,
    OwnerKind,
    ConflictKind,
    PreviousFaction,
}

public readonly record struct CorporationGoalMatchValue(CorporationGoalMatchField Field, long Id);

public sealed record CorporationGoalMatchGroup(ImmutableArray<CorporationGoalMatchValue> AnyOf);

public sealed record CorporationGoalMatchAlternative(ImmutableArray<CorporationGoalMatchGroup> AllOf);

public sealed record CorporationGoalCriteria(
    ProjectContributionKind Kind,
    ImmutableArray<CorporationGoalMatchAlternative> Alternatives,
    bool IncludeCapsules = false
)
{
    public bool Matches(ProjectContribution contribution) =>
        (Kind != ProjectContributionKind.ShipInsurance || IncludeCapsules || !contribution.IsCapsule)
        && Alternatives.Any(alternative => alternative.AllOf.All(group => group.AnyOf.Any(value => Matches(value, contribution))));

    private static bool Matches(CorporationGoalMatchValue value, ProjectContribution contribution) =>
        value.Id
        == (
            value.Field switch
            {
                CorporationGoalMatchField.Type => contribution.TypeId,
                CorporationGoalMatchField.Group => contribution.GroupId,
                CorporationGoalMatchField.ShipClass => contribution.ShipClassId,
                CorporationGoalMatchField.System => contribution.SolarSystemId,
                CorporationGoalMatchField.Constellation => contribution.ConstellationId,
                CorporationGoalMatchField.Region => contribution.RegionId,
                CorporationGoalMatchField.Location => contribution.LocationId,
                CorporationGoalMatchField.Office => contribution.OfficeId,
                CorporationGoalMatchField.Target => contribution.TargetId,
                CorporationGoalMatchField.Character => contribution.TargetCharacterId,
                CorporationGoalMatchField.Corporation => contribution.TargetCorporationId,
                CorporationGoalMatchField.Alliance => contribution.TargetAllianceId,
                CorporationGoalMatchField.Faction => contribution.TargetFactionId,
                CorporationGoalMatchField.PreviousFaction => contribution.PreviousFactionId,
                CorporationGoalMatchField.Variant => contribution.VariantId,
                CorporationGoalMatchField.OwnerKind => contribution.OnBehalfOfCorporation ? 2 : 1,
                CorporationGoalMatchField.ConflictKind => contribution.IsPvp ? 2 : 3,
                _ => 0,
            }
        );
}
