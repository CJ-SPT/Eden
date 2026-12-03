using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

internal sealed partial class PlayerBountyStore
{
    private const int ReimbursementTargetLimit = 16;
    private const int ReimbursementPlacementLimit = 128;

    public void ReimburseRetiredTargets()
    {
        using var world = Resident().Economy.Begin(TransactionParticipants.None);
        long now = clock.GetUtcNow().ToFileTime();
        int reimbursed = 0;
        foreach (
            var pool in world
                .Filter<SavedPlayerBounty>(row => row.Kind == PlayerBountyOwnerKind.Character && row.PoolCents > 0)
                .OrderBy(row => row.OwnerId)
        )
        {
            if (
                world.Set<SavedCharacterDeletion>().Find(pool.OwnerId)?.DeletedAt is not long retiredAt
                || retiredAt <= 0
                || retiredAt > now
            )
            {
                continue;
            }
            var placements = VerifiedUnspentPlacements(world, pool);
            if (placements.Length == 0)
            {
                continue;
            }
            foreach (var placement in placements)
            {
                CreditReimbursement(world, placement, now);
            }
            pool.PoolCents = 0;
            if (++reimbursed == ReimbursementTargetLimit)
            {
                break;
            }
        }
        if (reimbursed > 0)
        {
            world.Commit();
        }
    }

    private static SavedPlayerBountyPlacement[] VerifiedUnspentPlacements(WorldAction world, SavedPlayerBounty pool)
    {
        var placements = world
            .Filter<SavedPlayerBountyPlacement>(row => row.TargetId == pool.OwnerId)
            .OrderBy(row => row.Id)
            .Take(ReimbursementPlacementLimit + 1)
            .ToArray();
        if (placements.Length is 0 or > ReimbursementPlacementLimit)
        {
            return [];
        }
        // Original placements and their debits are immutable. Exact equality proves that this pool has never paid from them.
        long unaccounted = pool.PoolCents;
        foreach (var placement in placements)
        {
            if (placement.Kind != pool.Kind || placement.Cents < PlayerBountyRules.Minimum(pool.Kind) || placement.Cents > unaccounted)
            {
                return [];
            }
            unaccounted -= placement.Cents;
        }
        if (unaccounted != 0)
        {
            return [];
        }
        foreach (var funder in placements.GroupBy(placement => placement.ActorId))
        {
            long actor = funder.Key;
            if (
                world.Pilots.Find(actor) is not { AccountId: > 0 }
                || world.Set<SavedCharacterDeletion>().Find(actor)?.DeletedAt is not null
            )
            {
                return [];
            }
            var ids = funder.Select(placement => placement.Id).ToArray();
            var journal = world
                .Filter<SavedServicePayment>(entry =>
                    entry.PilotId == actor
                    && entry.Kind == WalletEntryType.PlayerBountyPlacement
                    && Enumerable.Contains(ids, entry.ContextId)
                )
                .ToLookup(entry => entry.ContextId);
            if (funder.Any(placement => !VerifiedDebit(journal[placement.Id], placement)))
            {
                return [];
            }
        }
        return placements;
    }

    private static bool VerifiedDebit(IEnumerable<SavedServicePayment> matches, SavedPlayerBountyPlacement placement) =>
        matches.Take(2).ToArray() is [var debit] && debit.CounterpartyId == placement.TargetId && debit.AmountCents == -placement.Cents;

    private static void CreditReimbursement(WorldAction world, SavedPlayerBountyPlacement placement, long now)
    {
        long refund = placement.Cents / 2;
        var wallet = world.Set<PilotWallet>().Find(placement.ActorId) ?? world.Add(new PilotWallet { PilotId = placement.ActorId }).Entity;
        if (wallet.Cents > long.MaxValue - refund)
        {
            throw new InvalidDataException("A funder's wallet cannot accept this bounty reimbursement.");
        }
        wallet.Cents += refund;
        world.Add(
            new SavedServicePayment
            {
                PilotId = placement.ActorId,
                CounterpartyId = placement.TargetId,
                ContextId = placement.Id,
                Kind = WalletEntryType.PlayerBountyReimbursement,
                AmountCents = refund,
                BalanceCents = wallet.Cents,
                Time = now,
            }
        );
    }
}
