using Eden.Gameplay.Combat;
using Eden.Infrastructure.Diagnostics;
using Eden.World.Runtime.Combat;

namespace Eden.World.Runtime;

internal sealed partial class LiveWorld
{
    internal IReadOnlyList<PlayerBountyPool> PlayerBountyPools(
        IReadOnlyList<long> owners,
        Func<IReadOnlyList<long>, PlayerBountyPool[]> load
    )
    {
        using var ownership = EnterShared("read player bounty pools");
        // A transaction can see provisional values. Keep them out of the shared view.
        if (HasOpenSqlTransaction || Economy.HasActiveAction || _shared.Reads is not { } reads)
        {
            return load(owners);
        }
        return reads.PlayerBountyPools(owners, load);
    }

    internal void ClearPlayerBountyPools()
    {
        using var ownership = EnterShared("clear player bounty cache");
        _shared.Reads?.ClearPlayerBountyPools();
    }
}

internal sealed partial class LiveReadModels
{
    private const int MaximumBountyPoolEntries = 2 * PlayerBountyRules.MaximumOwners;
    private readonly ResidentSnapshot<long, PlayerBountyPool> _bountyPools = new(
        "resident.playerBountyPools",
        "WorldPlayerBounty",
        "WorldPilot",
        "WorldCharacterDeletion",
        "WorldCorporation",
        "WorldAllianceMember",
        "WorldAlliance"
    );

    internal IReadOnlyList<PlayerBountyPool> PlayerBountyPools(
        IReadOnlyList<long> owners,
        Func<IReadOnlyList<long>, PlayerBountyPool[]> load
    )
    {
        var pools = new PlayerBountyPool[owners.Count];
        List<(long Owner, int Offset)>? missing = null;
        for (int offset = 0; offset < owners.Count; offset++)
        {
            long id = owners[offset];
            if (_bountyPools.TryRead(id, 0, out var cached))
            {
                pools[offset] = cached;
            }
            else
            {
                (missing ??= []).Add((id, offset));
            }
        }
        if (missing is null)
        {
            return pools;
        }
        using var phase = SessionPerformance.Phase("resident.playerBountyPoolLoad");
        var loaded = load(missing.Select(entry => entry.Owner).ToArray());
        for (int index = 0; index < loaded.Length; index++)
        {
            var entry = missing[index];
            pools[entry.Offset] = loaded[index];
            _bountyPools.Publish(entry.Owner, loaded[index], 0, long.MaxValue, MaximumBountyPoolEntries);
        }
        return pools;
    }

    private void ObservePlayerBountyPools(IReadOnlyCollection<CombatRowChange> changes) =>
        _bountyPools.ObserveValues(
            changes,
            (id, pool, change) =>
                change.Table switch
                {
                    "WorldCorporation" or "WorldAllianceMember" => id == change.Id || pool.Owner.CorporationId == change.Id,
                    "WorldAlliance" => id == change.Id || pool.Owner.AllianceId == change.Id,
                    _ => id == change.Id,
                }
        );

    internal void ClearPlayerBountyPools() => _bountyPools.Clear();
}
