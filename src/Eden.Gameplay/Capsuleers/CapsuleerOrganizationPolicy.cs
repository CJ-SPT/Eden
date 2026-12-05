using Eden.Gameplay.Corporations;

namespace Eden.Gameplay.Capsuleers;

public sealed record CapsuleerOrganizationPolicy
{
    public static CapsuleerOrganizationPolicy Default { get; } = new();
    public const int MaximumRecruitmentJumps = 12;
    public const int MaximumPartnerJumps = 5;
    public const int MaximumClaimJumps = 8;

    public int CorporationFoundingRoster { get; init; } = CapsuleerCorporationRules.FoundingRoster;
    public int CorporationAdvertisementTarget { get; init; } = CapsuleerCorporationRules.TargetMembers;
    public int CorporationBountyTaxPercent { get; init; } = (int)(100 * CapsuleerCorporationRules.BountyTaxRate);
    public int MiningRecruitmentTarget { get; init; } = 4;
    public int HaulingRecruitmentTarget { get; init; } = 5;
    public int CombatRecruitmentTarget { get; init; } = 3;
    public int RecruitmentJumps { get; init; } = CapsuleerRecruitmentRules.MaximumJumps;
    public int RelocationJumps { get; init; } = CapsuleerRecruitmentRules.MaximumJumps;
    public int RecruitmentReviewMinutes { get; init; } = 18;
    public int RecruitmentOfferMinutes { get; init; } = 4;
    public int RecruitmentApplicationMinutes { get; init; } = (int)CapsuleerRecruitmentRules.ApplicationLifetime.TotalMinutes;
    public int RecruitmentAdvertDays { get; init; } = CapsuleerRecruitmentRules.AdDays;
    public int MinimumTenureHours { get; init; } = (int)CapsuleerRecruitmentRules.MinimumTenure.TotalHours;
    public int SustainedInterestMinutes { get; init; } = (int)CapsuleerRecruitmentRules.SustainedInterest.TotalMinutes;
    public int MinimumSwitchImprovement { get; init; } = CapsuleerRecruitmentRules.MinimumSwitchImprovement;
    public int AllianceMinimumActiveMembers { get; init; } = CapsuleerCorporationRules.FoundingRoster;
    public int AllianceTargetCorporations { get; init; } = CapsuleerAllianceRules.TargetCorporations;
    public int AlliancePartnerJumps { get; init; } = 1;
    public int AllianceReviewSeconds { get; init; } = 15;
    public int SovereigntyMinimumCorporations { get; init; } = CapsuleerAllianceRules.FoundingCorporations;
    public int SovereigntyClaimMaximumJumps { get; init; } = CapsuleerAllianceRules.FirstClaimMaximumJumps;
    public int SovereigntyHubBidDays { get; init; } = CapsuleerAllianceRules.FirstHubOrderDays;
    public bool SovereigntyDefense { get; init; } = true;
    public int SovereigntyDefenseMaximumJumps { get; init; } = TrafficJourneyRules.MaximumJumps;
    public bool SovereigntyUpkeep { get; init; } = true;
    public int SovereigntySupplyMaximumJumps { get; init; } = CapsuleerAllianceRules.FirstClaimMaximumJumps;

    public void Validate()
    {
        Range(CorporationFoundingRoster, 1, 24, "Corporation founding roster");
        Range(CorporationAdvertisementTarget, 1, 48, "Corporation advertisement roster target");
        Range(CorporationBountyTaxPercent, 0, 100, "New corporation bounty tax percent");
        Range(MiningRecruitmentTarget, 0, 24, "Mining recruitment target");
        Range(HaulingRecruitmentTarget, 0, 24, "Hauling recruitment target");
        Range(CombatRecruitmentTarget, 0, 24, "Combat recruitment target");
        Range(RecruitmentJumps, 0, MaximumRecruitmentJumps, "Recruitment jump count");
        Range(RelocationJumps, 0, MaximumRecruitmentJumps, "Relocation jump count");
        Range(RecruitmentReviewMinutes, 1, 120, "Recruitment review delay in minutes");
        Range(RecruitmentOfferMinutes, 1, 60, "Recruitment offer review delay in minutes");
        Range(RecruitmentApplicationMinutes, 10, 1440, "Bot application lifetime in minutes");
        Range(RecruitmentAdvertDays, 1, CorporationRecruitmentRules.MaximumDays, "Recruitment advertisement days");
        Range(MinimumTenureHours, 0, 168, "Minimum employer tenure in hours");
        Range(SustainedInterestMinutes, 0, 1440, "Sustained employer interest in minutes");
        Range(MinimumSwitchImprovement, 0, 100, "Minimum employer offer improvement");
        Range(AllianceMinimumActiveMembers, 1, 24, "Minimum active pilots in an alliance corporation");
        Range(AllianceTargetCorporations, CapsuleerAllianceRules.FoundingCorporations, 16, "Alliance corporation target");
        Range(AlliancePartnerJumps, 0, MaximumPartnerJumps, "Alliance partner jump count");
        Range(AllianceReviewSeconds, 5, 300, "Alliance planning interval in seconds");
        Range(SovereigntyMinimumCorporations, 1, 16, "Alliance corporations required for a sovereignty claim");
        Range(SovereigntyClaimMaximumJumps, 0, MaximumClaimJumps, "Sovereignty claim jump count");
        if (SovereigntyHubBidDays is not (1 or 3 or 7 or 14 or 30 or 90))
        {
            throw new InvalidDataException("Sovereignty hub bids must last 1, 3, 7, 14, 30, or 90 days.");
        }
        Range(SovereigntyDefenseMaximumJumps, 0, TrafficJourneyRules.MaximumJumps, "Sovereignty defense jump count");
        Range(SovereigntySupplyMaximumJumps, 0, MaximumRecruitmentJumps, "Sovereignty supply jump count");
    }

    private static void Range(int value, int minimum, int maximum, string name)
    {
        if (value < minimum || value > maximum)
        {
            throw new InvalidDataException($"{name} must be between {minimum} and {maximum}.");
        }
    }
}
