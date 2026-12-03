using System.Collections.Frozen;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat.Npcs;
using Eden.Data.World.Inventory;
using Eden.Gameplay.Characters;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Docking;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Insurance;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Combat.Npcs;

[Injectable]
internal sealed class DynamicBountyStore(WorldDatabase database, TimeProvider clock) : IDynamicBounties
{
    private static readonly CatalogDefinition<FrozenSet<int>> s_eligible = new(
        "dynamic-bounties/eligible-systems",
        (catalog, _) =>
            catalog
                .Definitions.Systems.Values.Where(system =>
                    DynamicBountyRules.IsEligible(system.Id, system.RegionId, catalog.SystemPolitics(system.Id).Security)
                )
                .Select(system => system.Id)
                .ToFrozenSet(),
        Estimate: systems => 1_024 + 32L * systems.Count
    );

    private ResidentEconomy Resident =>
        LiveWorld.Find(database.Path)?.Economy ?? throw new InvalidDataException("Dynamic bounties require the resident world.");

    public DynamicBountyOutput Read(int systemId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        if (!Eligible(catalog).Contains(systemId))
        {
            return new(1m, false);
        }
        return Resident.Inspect(world => new DynamicBountyOutput(Rate(world.Set<SavedDynamicBounty>().Find(systemId), Now), true));
    }

    public IReadOnlyDictionary<int, double> ReadMap()
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        var eligible = Eligible(catalog);
        if (eligible.Count == 0)
        {
            return FrozenDictionary<int, double>.Empty;
        }
        var (now, states) = Resident.Inspect(world =>
            (Now, world.Set<SavedDynamicBounty>().AsEnumerable().ToDictionary(row => row.SystemId))
        );
        return eligible.Order().ToDictionary(id => id, id => (double)Rate(states.GetValueOrDefault(id), now));
    }

    internal static decimal BeginAward(WorldAction world, CatalogDbContext catalog, int system, long now) =>
        Eligible(catalog).Contains(system) ? DynamicBountyRules.Multiplier(Advance(GetOrCreate(world, system, now), now)) : 1m;

    internal static void RecordPaid(EconomyTransaction world, int system, long cents, long now)
    {
        if (world.Set<SavedDynamicBounty>().Find(system) is { } row)
        {
            Advance(row, now);
            row.PaidCents += Math.Min(cents, long.MaxValue - row.PaidCents);
        }
    }

    internal static void RecordLoss(
        WorldAction world,
        CatalogDbContext catalog,
        Pilot victim,
        Ship hull,
        CombatParty final,
        int system,
        long now
    )
    {
        if (
            !Eligible(catalog).Contains(system)
            || final.CharacterId is not long killer
            || killer == victim.Id
            || world.Pilots.Find(killer) is not { } attacker
            || attacker.AccountId == victim.AccountId
            || catalog.Definitions.Items.GetValueOrDefault(hull.TypeId)?.GroupId
                is null
                    or FleetDefinitions.CapsuleGroup
                    or FleetDefinitions.CorvetteGroup
        )
        {
            return;
        }
        long cents = PilotInsuranceStore.Value(world, catalog, hull.TypeId);
        if (cents > 0)
        {
            var row = GetOrCreate(world, system, now);
            Advance(row, now);
            row.LossCents += Math.Min(cents, long.MaxValue - row.LossCents);
        }
    }

    private static SavedDynamicBounty GetOrCreate(WorldAction world, int system, long now) =>
        world.Set<SavedDynamicBounty>().Find(system)
        ?? world
            .Add(
                new SavedDynamicBounty
                {
                    SystemId = system,
                    PeriodStartedAt = now,
                    OutputMillionths = DynamicBountyRules.Scale,
                }
            )
            .Entity;

    private static DynamicBountyPeriod Advance(SavedDynamicBounty row, long now)
    {
        var period = DynamicBountyRules.Project(Period(row), now);
        row.PeriodStartedAt = period.StartedAt;
        row.OutputMillionths = period.Millionths;
        row.PaidCents = period.PaidCents;
        row.LossCents = period.LossCents;
        return period;
    }

    private static FrozenSet<int> Eligible(CatalogDbContext catalog) => catalog.GlobalDefinition(s_eligible);

    private static DynamicBountyPeriod Period(SavedDynamicBounty row) =>
        new(row.PeriodStartedAt, row.OutputMillionths, row.PaidCents, row.LossCents);

    private static decimal Rate(SavedDynamicBounty? row, long now) =>
        row is null ? DynamicBountyRules.Equilibrium : DynamicBountyRules.Multiplier(DynamicBountyRules.Project(Period(row), now));

    private long Now => clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
}
