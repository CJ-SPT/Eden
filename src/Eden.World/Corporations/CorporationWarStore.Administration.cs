using Eden.Data.World.Corporations;
using Eden.Gameplay.Corporations;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Corporations;

internal sealed partial class CorporationWarStore
{
    private static readonly long s_maximumFileTime = DateTimeOffset.MaxValue.ToFileTime();

    public void SetDeclarationTime(long pilotId, long warId, long declaredAt)
    {
        long now = Now;
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        var war = AdministeredWar(world, pilotId, warId);
        if (
            war.EndingAt is not null
            || now >= war.StartsAt
            || declaredAt <= 0
            || declaredAt > s_maximumFileTime - CorporationWarRules.Warmup
        )
        {
            throw new InvalidDataException("Choose a declaration time for a war still in its warmup.");
        }
        long startsAt = declaredAt + CorporationWarRules.Warmup;
        if (war.BillDueAt <= startsAt)
        {
            throw new InvalidDataException("The war must start before its next bill is due.");
        }
        war.DeclaredAt = declaredAt;
        war.StartsAt = startsAt;
        world.Commit();
    }

    public void SetFinishTime(long pilotId, long warId, long finishesAt)
    {
        long now = Now;
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        var war = AdministeredWar(world, pilotId, warId);
        Settle(world, war, now);
        long? currentFinish = Finish(war);
        long finish = Math.Max(now, finishesAt);
        if (
            war.EndingAt is not null && war.ReasonEnded != CorporationWarEndReason.Retracted
            || currentFinish <= now
            || finishesAt <= 0
            || finishesAt > s_maximumFileTime
            || currentFinish < finish
        )
        {
            throw new InvalidDataException("Choose a finish time within the current war's remaining period.");
        }
        if (war.EndsAt != finish)
        {
            End(world, war, CorporationWarEndReason.Retracted, now, finish - CorporationWarRules.Cooldown);
            world.Commit();
        }
    }

    public void JoinDefender(long pilotId, long warId, int attackerId, int joiningOwnerId)
    {
        long now = Now;
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        if (OperatorOrganization(world, pilotId) != joiningOwnerId)
        {
            throw new InvalidDataException("Join the defender with your current organization.");
        }
        var war = OpenNegotiationWar(world, warId, now);
        if (war.AttackerId != attackerId)
        {
            throw new InvalidDataException("Choose the attacker of the selected war.");
        }
        if (world.Set<SavedCorporationWarAlly>().Find(warId, joiningOwnerId)?.EndsAt > now)
        {
            return;
        }
        CheckAlly(world, war, joiningOwnerId, now);
        SaveAlly(world, war, joiningOwnerId, now);
        world.Commit();
    }

    public void AdjustAlly(long pilotId, long warId, int allyId, CorporationWarAllyAdjustment adjustment)
    {
        long now = Now;
        using var world = Resident.Economy.Begin(TransactionParticipants.None);
        int owner = OperatorOrganization(world, pilotId);
        var war = OpenNegotiationWar(world, warId, now);
        if (
            war.Mutual
            || (owner != war.DefenderId && owner != allyId)
            || world.Set<SavedCorporationWarAlly>().Find(warId, allyId) is not { } ally
            || ally.EndsAt <= now
        )
        {
            throw new InvalidDataException("Choose a current ally of your own defending organization.");
        }

        switch (adjustment)
        {
            case CorporationWarAllyAdjustment.Activate:
                ally.StartsAt = Math.Min(ally.StartsAt, now);
                break;
            case CorporationWarAllyAdjustment.Deactivate when ally.StartsAt <= now:
                ally.EndsAt = now;
                break;
            case CorporationWarAllyAdjustment.ExtendOneWeek when ally.StartsAt <= now:
                if (ally.EndsAt > s_maximumFileTime - CorporationWarRules.BillingPeriod)
                {
                    throw new InvalidDataException("The ally contract cannot be extended beyond the supported dates.");
                }
                ally.EndsAt += CorporationWarRules.BillingPeriod;
                break;
            default:
                throw new InvalidDataException("Start defending before changing the ally contract's finish time.");
        }
        world.Commit();
    }

    private static SavedCorporationWar AdministeredWar(WorldAction world, long pilotId, long warId)
    {
        int owner = OperatorOrganization(world, pilotId);
        return world.Set<SavedCorporationWar>().Find(warId) is { } war && (owner == war.AttackerId || owner == war.DefenderId)
            ? war
            : throw new InvalidDataException("Choose a war involving your corporation or alliance.");
    }

    private static int OperatorOrganization(WorldAction world, long pilotId)
    {
        int corporationId = world.Pilots.Find(pilotId)?.CorporationId ?? 0;
        int organization = Organization(world, corporationId);
        return IsOrganization(world, organization)
            ? organization
            : throw new InvalidDataException("Choose a pilot in a player corporation or alliance.");
    }
}
