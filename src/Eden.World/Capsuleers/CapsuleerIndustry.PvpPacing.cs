using Eden.Data.World.Characters;
using Eden.Gameplay.Capsuleers;
using Eden.World.Runtime.Economy;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    internal static void RecordEarnedPvpLoss(WorldAction world, Pilot pilot, long ship)
    {
        if (world is not EconomyTransaction || pilot.AccountId != CapsuleerCommunityStore.MinerAccountId)
        {
            return;
        }
        var organization = CapsuleerCorporations.Organization(world, pilot.Id);
        if (organization.EarnedPvpShipId != ship)
        {
            return;
        }
        var pacing = organization.PvpPacing ?? new();
        var next = pacing with { LatestLossAt = world.ActiveTicks, LatestReturnAt = null };
        CapsuleerCorporations.SaveOrganization(world, pilot.Id, organization with { PvpPacing = next });
    }

    internal static void RecordEarnedPvpSortie(WorldAction world, long pilot, long ship)
    {
        if (world is not EconomyTransaction)
        {
            return;
        }
        var organization = CapsuleerCorporations.Organization(world, pilot);
        if (organization.EarnedPvpShipId != ship)
        {
            return;
        }
        var pacing = organization.PvpPacing ?? new();
        bool first = pacing.FirstPurchaseAt.HasValue && !pacing.FirstSortieAt.HasValue;
        bool recovered = pacing.LatestLossAt.HasValue && !pacing.LatestReturnAt.HasValue;
        if (!first && !recovered)
        {
            return;
        }
        long elapsed = world.ActiveTicks;
        var next = pacing with
        {
            FirstSortieAt = first ? elapsed : pacing.FirstSortieAt,
            LatestReturnAt = recovered ? elapsed : pacing.LatestReturnAt,
        };
        CapsuleerCorporations.SaveOrganization(world, pilot, organization with { PvpPacing = next });
    }
}
