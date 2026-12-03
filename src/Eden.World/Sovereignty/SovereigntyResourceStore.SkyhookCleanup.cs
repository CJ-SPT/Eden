using Eden.Data.World.Alliances;
using Eden.Data.World.Corporations;
using Eden.Data.World.Sovereignty;
using Eden.Data.World.Structures;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Market;
using Eden.Gameplay.Sovereignty;
using Eden.Gameplay.Structures;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Storage;

namespace Eden.World.Sovereignty;

internal sealed partial class SovereigntyResourceStore
{
    public IReadOnlyList<long> AcquireSkyhooks(long pilotId, IReadOnlyList<long> ids, long? accessGroupId) =>
        CleanupSkyhooks(pilotId, ids, acquire: true, accessGroupId);

    public IReadOnlyList<long> DestroySkyhooks(long pilotId, IReadOnlyList<long> ids) =>
        CleanupSkyhooks(pilotId, ids, acquire: false, accessGroupId: null);

    private long[] CleanupSkyhooks(long pilotId, IReadOnlyList<long> ids, bool acquire, long? accessGroupId)
    {
        using var action = Live.Economy.Begin(new(pilots: [pilotId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = action.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose your selected pilot.");
        int system = CurrentSystem(action, catalog, pilot.ActiveShip);
        var claim = RequireSystemClaim(action, system);
        RequireClaimAccess(action, pilotId, claim, manage: true);
        long now = Now;
        if (now < claim.ClaimedAt || now - claim.ClaimedAt > SovereigntyResourceRules.SkyhookCleanupWindow)
        {
            throw new InvalidDataException("The Sovereignty Hub's Skyhook cleanup window has closed.");
        }
        if (acquire)
        {
            RequireManagedAccessGroup(action, pilotId, accessGroupId);
        }

        List<(SavedSovereigntySkyhook Hook, SavedStructure Structure)> candidates = [];
        foreach (long id in ids.Distinct())
        {
            if (
                action.Set<SavedSovereigntySkyhook>().Find(id) is { } hook
                && hook.SystemId == system
                && action.Set<SavedStructure>().Find(id)
                    is { State: not StructureState.Destroyed and not StructureState.Unanchored } structure
                && action.Set<SavedAllianceMember>().Find(hook.CorporationId)?.AllianceId != claim.AllianceId
            )
            {
                candidates.Add((hook, structure));
            }
        }
        if (candidates.Count == 0)
        {
            return [];
        }
        const long fee = SovereigntyResourceRules.SkyhookClaimFeeCents;
        if (acquire && action.Set<SavedCorporation>().Find(claim.CorporationId)!.BalanceCents < checked(candidates.Count * fee))
        {
            throw new InvalidDataException("The corporation wallet cannot cover the selected Skyhook claim fees.");
        }

        SovereigntyResourcePersistence.Advance(action, catalog, now);
        var selected = action.Set<SavedStructureReinforcementDefault>().Find(claim.CorporationId);
        foreach (var (hook, structure) in candidates)
        {
            if (acquire)
            {
                CorporationWalletStore.Pay(
                    action,
                    claim.CorporationId,
                    hook.CorporationId,
                    hook.Id,
                    WalletEntryType.SkyhookClaimFee,
                    -fee,
                    now
                );
                hook.CorporationId = claim.CorporationId;
                hook.CollectionAccessGroupId = accessGroupId;
                structure.CorporationId = claim.CorporationId;
                structure.ReinforceWeekday = 0;
                structure.ReinforceHour = selected?.Hour ?? StructureRules.DefaultReinforceHour;
                structure.NextReinforceWeekday = null;
                structure.NextReinforceHour = null;
                structure.NextReinforceApply = null;
            }
            else
            {
                hook.Active = false;
                hook.CollectionAccessGroupId = null;
                hook.Secured = 0;
                hook.Surplus = 0;
                structure.State = StructureState.Destroyed;
                structure.StateStartedAt = now;
                structure.StateEndsAt = null;
            }
        }
        SovereigntyResourcePersistence.Refresh(action, catalog, now);
        action.Commit();
        return candidates.Select(candidate => candidate.Hook.Id).ToArray();
    }
}
