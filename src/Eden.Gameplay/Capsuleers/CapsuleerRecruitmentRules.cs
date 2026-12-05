namespace Eden.Gameplay.Capsuleers;

public static class CapsuleerRecruitmentRules
{
    public const int MaximumJumps = 7;
    public const int MaximumSearchSystems = 64;
    public const int MinimumOfferScore = 12;
    public const int AdDays = 1;
    public const int MinimumSwitchImprovement = 8;
    public const int ReferralValue = 6;
    public const int MaximumContacts = 4;

    public static readonly TimeSpan MinimumTenure = TimeSpan.FromHours(8);
    public static readonly TimeSpan SustainedInterest = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan ApplicationLifetime = TimeSpan.FromHours(2);
    public static readonly TimeSpan ContactLifetime = TimeSpan.FromHours(24);

    public static TimeSpan ReviewDelay(long pilotId, CapsuleerOrganizationPolicy? policy = null) =>
        TimeSpan.FromMinutes(
            (policy ?? CapsuleerOrganizationPolicy.Default).RecruitmentReviewMinutes + (int)(unchecked((ulong)pilotId) % 23)
        );

    public static TimeSpan OfferDelay(long pilotId, CapsuleerOrganizationPolicy? policy = null) =>
        OfferDelay(pilotId, (policy ?? CapsuleerOrganizationPolicy.Default).RecruitmentOfferMinutes);

    public static TimeSpan OfferDelay(long pilotId, int baseMinutes) =>
        TimeSpan.FromMinutes(baseMinutes + (int)(unchecked((ulong)pilotId) % 7));

    public static int DesiredMembers(CapsuleerProfession profession, CapsuleerOrganizationPolicy? policy = null)
    {
        policy ??= CapsuleerOrganizationPolicy.Default;
        return profession switch
        {
            CapsuleerProfession.Mining => policy.MiningRecruitmentTarget,
            CapsuleerProfession.Hauling => policy.HaulingRecruitmentTarget,
            CapsuleerProfession.Combat => policy.CombatRecruitmentTarget,
            _ => 0,
        };
    }

    public static int OfferScore(long pilotId, int corporationId, int vacancies, bool services, double tax, int jumps, int unsafeJumps)
    {
        ulong preference = CapsuleerProvisioningRules.Seed(pilotId, corporationId, CapsuleerCareer.Hauling);
        return 15 + vacancies * 3 + (services ? 5 : 0) + (int)(preference % 8) - (int)(tax * 50) - jumps * 2 - unsafeJumps * 3;
    }
}
