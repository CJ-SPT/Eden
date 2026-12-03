using Eden.Data.World.Alliances;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Economy;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat;

[Injectable]
internal sealed partial class PlayerBountyStore(WorldDatabase database, TimeProvider clock) : IPlayerBounties
{
    private const int Concord = 1000125;
    private const string PlacementSequence = "WorldPlayerBountyPlacement";

    public bool Enabled => LiveWorld.Find(database.Path)?.PlayerBounties == true;

    public PlayerBountyPool Place(long actorId, long targetId, long cents)
    {
        using var world = Resident().Economy.Begin(new(pilots: [actorId]));
        var owner = Resolve(world, targetId) ?? throw new InvalidDataException("Choose an active player, corporation, or alliance.");
        var row = Bounty(world, owner.Id, owner.Kind);
        if (cents < PlayerBountyRules.Minimum(owner.Kind) || cents > long.MaxValue - row.PoolCents)
        {
            throw new InvalidDataException("The amount is outside the target's permitted bounty range.");
        }
        long id = world.Next(PlacementSequence);
        EconomicStore.Pay(world, actorId, targetId, id, WalletEntryType.PlayerBountyPlacement, cents, world.FittingTime);
        row.PoolCents += cents;
        world.Add(
            new SavedPlayerBountyPlacement
            {
                Id = id,
                ActorId = actorId,
                TargetId = owner.Id,
                Kind = owner.Kind,
                Cents = cents,
            }
        );
        world.Commit();
        return new(owner, row.PoolCents);
    }

    public IReadOnlyList<PlayerBountyPool> Read(IReadOnlyCollection<long> targetIds)
    {
        if (targetIds.Count > PlayerBountyRules.MaximumOwners || targetIds.Any(id => id <= 0))
        {
            throw new InvalidDataException("Supply a bounded set of positive bounty owner IDs.");
        }
        long[] owners = targetIds.Order().ToArray();
        if (LiveWorld.Find(database.Path) is not { PlayerBounties: true } live || owners.Length == 0)
        {
            return owners.Select(id => new PlayerBountyPool(new(id, PlayerBountyOwnerKind.Character), 0)).ToArray();
        }

        return live.PlayerBountyPools(
            owners,
            ids =>
                live.Economy.Inspect(world =>
                    ids.Select(id =>
                            world.Set<SavedPlayerBounty>().Find(id) is { PoolCents: > 0 } row
                                ? Pool(world, row)
                                : new PlayerBountyPool(new(id, PlayerBountyOwnerKind.Character), 0)
                        )
                        .ToArray()
                )
        );
    }

    public void ClearPoolCache() => Resident().ClearPlayerBountyPools();

    public IReadOnlyList<PlayerBountyPlacement> Placed(long actorId) =>
        Resident()
            .Economy.Inspect(
                world =>
                    world
                        .Filter<SavedPlayerBountyPlacement>(row => row.ActorId == actorId)
                        .OrderByDescending(row => row.Id)
                        .Select(row => new PlayerBountyPlacement(row.Id, Owner(world, row.TargetId, row.Kind), row.Cents))
                        .ToArray(),
                new(pilots: [actorId])
            );

    public IReadOnlyList<PlayerBountyPool> Top(PlayerBountyOwnerKind kind, int page) =>
        Resident()
            .Economy.Inspect(world =>
                OrderedPools(world, kind)
                    .Skip(page * PlayerBountyRules.PageSize)
                    .Take(PlayerBountyRules.PageSize)
                    .Select(row => Pool(world, row))
                    .ToArray()
            );

    public PlayerBountyRank? Search(PlayerBountyOwnerKind kind, long targetId) =>
        Resident()
            .Economy.Inspect(world =>
                OrderedPools(world, kind)
                    .AsEnumerable()
                    .Select((row, index) => (Row: row, Index: index))
                    .Where(pair => pair.Row.OwnerId == targetId)
                    .Select(pair => new PlayerBountyRank(pair.Index, Pool(world, pair.Row)))
                    .FirstOrDefault()
            );

    public IReadOnlyList<PlayerBountyHunter> Hunters(PlayerBountyOwnerKind kind, int page) =>
        Resident()
            .Economy.Inspect(world =>
                world
                    .Filter<SavedPlayerBounty>(row => row.Kind == kind && row.ClaimedCents > 0)
                    .OrderByDescending(row => row.ClaimedCents)
                    .ThenByDescending(row => row.Kills)
                    .ThenBy(row => row.OwnerId)
                    .Skip(page * PlayerBountyRules.PageSize)
                    .Take(PlayerBountyRules.PageSize)
                    .AsEnumerable()
                    .Select(
                        (row, index) =>
                            new PlayerBountyHunter(
                                page * PlayerBountyRules.PageSize + index + 1,
                                Owner(world, row.OwnerId, row.Kind),
                                row.ClaimedCents,
                                row.Kills
                            )
                    )
                    .ToArray()
            );

    internal static void Settle(WorldAction world, CatalogDbContext catalog, ShipCombatReport report)
    {
        if (
            LiveWorld.Find(world.WorldPath) is not { PlayerBounties: true }
            || world is not EconomyTransaction
            || report.Victim.CharacterId is not long victimId
        )
        {
            return;
        }

        long[] ids = [victimId, report.Victim.CorporationId, report.Victim.AllianceId.GetValueOrDefault()];
        var pools = ids.Where(id => id > 0)
            .Select(id => world.Set<SavedPlayerBounty>().Find(id))
            .OfType<SavedPlayerBounty>()
            .Where(p => p.PoolCents > 0)
            .ToArray();
        if (pools.Length == 0)
        {
            return;
        }

        long? recipient = report.FinalBlow.CharacterId;
        if (recipient is null && report.FinalBlow.CorporationId == Concord)
        {
            recipient = report
                .OtherAttackers.Where(a => a.CharacterId is long id && id != victimId && a.Damage > 0)
                .OrderByDescending(a => a.Damage)
                .ThenBy(a => a.CharacterId)
                .FirstOrDefault()
                ?.CharacterId;
        }
        if (recipient is not long hunterId || hunterId == victimId || world.Pilots.Find(hunterId) is not { AccountId: > 0 } hunter)
        {
            return;
        }

        var wallet = world.Set<PilotWallet>().Find(hunterId);
        long balance = wallet?.Cents ?? 0;
        long cap = PlayerBountyRules.LossCap(CorporationWarReportStore.LossValue(world, catalog, report).Lost);
        long remaining = Math.Min(cap, long.MaxValue - balance);
        long amount = 0;
        foreach (var pool in pools)
        {
            long funded = Math.Min(remaining, pool.PoolCents);
            pool.PoolCents -= funded;
            remaining -= funded;
            amount += funded;
        }
        if (amount <= 0)
        {
            return;
        }

        wallet ??= world.Add(new PilotWallet { PilotId = hunterId }).Entity;
        wallet.Cents += amount;
        world.Add(
            new SavedServicePayment
            {
                PilotId = hunterId,
                CounterpartyId = victimId,
                ContextId = report.Id,
                Kind = WalletEntryType.PlayerBountyPrize,
                AmountCents = amount,
                BalanceCents = wallet.Cents,
                Time = report.Time,
            }
        );
        RecordHunter(world, hunterId, PlayerBountyOwnerKind.Character, amount);
        if (world.Set<SavedCorporation>().Find(hunter.CorporationId) is { ClosedAt: null })
        {
            RecordHunter(world, hunter.CorporationId, PlayerBountyOwnerKind.Corporation, amount);
            if (world.Set<SavedAllianceMember>().Find(hunter.CorporationId) is { AllianceId: var alliance })
            {
                RecordHunter(world, alliance, PlayerBountyOwnerKind.Alliance, amount);
            }
        }
    }

    private static void RecordHunter(WorldAction world, long id, PlayerBountyOwnerKind kind, long amount)
    {
        var row = Bounty(world, id, kind);
        row.ClaimedCents += Math.Min(amount, long.MaxValue - row.ClaimedCents);
        row.Kills += row.Kills < int.MaxValue ? 1 : 0;
    }

    private static SavedPlayerBounty Bounty(WorldAction world, long id, PlayerBountyOwnerKind kind) =>
        world.Set<SavedPlayerBounty>().Find(id) ?? world.Add(new SavedPlayerBounty { OwnerId = id, Kind = kind }).Entity;

    private static IOrderedQueryable<SavedPlayerBounty> OrderedPools(WorldAction world, PlayerBountyOwnerKind kind) =>
        world
            .Filter<SavedPlayerBounty>(row => row.Kind == kind && row.PoolCents > 0)
            .OrderByDescending(row => row.PoolCents)
            .ThenBy(row => row.OwnerId);

    private static PlayerBountyPool Pool(WorldAction world, SavedPlayerBounty row) =>
        new(Owner(world, row.OwnerId, row.Kind), row.PoolCents);

    private static PlayerBountyOwner Owner(WorldAction world, long id, PlayerBountyOwnerKind kind) => Resolve(world, id) ?? new(id, kind);

    private static PlayerBountyOwner? Resolve(WorldAction world, long id)
    {
        if (world.Pilots.Find(id) is { AccountId: > 0 } pilot && world.Set<SavedCharacterDeletion>().Find(id)?.DeletedAt is null)
        {
            return new(id, PlayerBountyOwnerKind.Character, pilot.CorporationId, Alliance(world, pilot.CorporationId));
        }
        if (world.Set<SavedCorporation>().Find(id) is { ClosedAt: null } corporation)
        {
            return new(id, PlayerBountyOwnerKind.Corporation, corporation.Id, Alliance(world, corporation.Id));
        }
        return world.Set<SavedAlliance>().Find(id) is { ClosedAt: null } alliance
            ? new(id, PlayerBountyOwnerKind.Alliance, AllianceId: alliance.Id)
            : null;
    }

    private static int? Alliance(WorldAction world, int corporationId) => world.Set<SavedAllianceMember>().Find(corporationId)?.AllianceId;

    private LiveWorld Resident() =>
        LiveWorld.Find(database.Path) is { PlayerBounties: true } live
            ? live
            : throw new InvalidDataException("Historical player bounties are disabled.");
}
