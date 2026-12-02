using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.World.Characters;
using Eden.Data.World.Economy;
using Eden.Data.World.Market;
using Eden.Data.World.Mining;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Economy;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Mining;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Characters;
using Eden.World.Corporations;
using Eden.World.Industry;
using Eden.World.Market;
using Eden.World.Mining;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Economy;

[Injectable]
internal sealed class EconomicStore(WorldDatabase database) : IEconomicPrices
{
    private sealed record BeltLocation(int BeltId, int SystemId);

    internal static void CheckCatalog(CatalogDbContext catalog, EconomicConfiguration settings)
    {
        if (
            settings.AdjustedPrices.Any(p => !catalog.Definitions.Items.ContainsKey(p.TypeId))
            || settings.ManufacturingIndices.Any(i => !catalog.Definitions.Systems.ContainsKey(i.SystemId))
        )
        {
            throw new InvalidDataException("Economic configuration references an unknown type or solar system.");
        }
    }

    public IReadOnlyList<AdjustedPrice> Prices() =>
        WorldActionScope.Inspect<IReadOnlyList<AdjustedPrice>>(
            database,
            world =>
                Enabled(world)
                    ? world
                        .Set<SavedAdjustedPrice>()
                        .OrderBy(p => p.TypeId)
                        .AsEnumerable()
                        .Select(p => new AdjustedPrice(p.TypeId, p.PriceIsk))
                        .ToArray()
                    : []
        );

    internal static bool Enabled(WorldDbContext world) => Policy(world).ChargeServiceCosts;

    internal static SavedEconomicPolicy Policy(WorldDbContext world) => world.Set<SavedEconomicPolicy>().Single();

    internal static bool Enabled(WorldAction world) => world.Set<SavedEconomicPolicy>().Single().ChargeServiceCosts;

    internal static decimal Index(WorldDbContext world, int system) =>
        world.Set<SavedManufacturingIndex>().Find(system)?.Index ?? Policy(world).DefaultManufacturingIndex;

    internal static decimal Index(WorldAction world, int system, IndustryActivity activity, long now) =>
        world.Set<SavedManufacturingIndex>().Find(system)?.Index
        ?? world.IndustryCostIndex(system, activity, now, world.Set<SavedEconomicPolicy>().Single().DefaultManufacturingIndex);

    internal static decimal AdjustedPrice(WorldAction world, int typeId) => world.Set<SavedAdjustedPrice>().Find(typeId)?.PriceIsk ?? 0;

    internal static Dictionary<int, decimal> Prices(WorldAction world) =>
        world.Set<SavedAdjustedPrice>().ToDictionary(p => p.TypeId, p => p.PriceIsk);

    internal static Dictionary<int, decimal> Prices(WorldDbContext world) =>
        world.Set<SavedAdjustedPrice>().AsNoTracking().ToDictionary(p => p.TypeId, p => p.PriceIsk);

    internal static void Initialize(WorldDbContext world, CatalogDbContext catalog, bool newEconomy, EconomicConfiguration? configuration)
    {
        if (!world.Set<SavedEconomicPolicy>().Any())
        {
            var settings = configuration ?? new EconomicConfiguration { ChargeServiceCosts = newEconomy };
            EconomicRules.Validate(settings);
            world.Add(
                new SavedEconomicPolicy
                {
                    ChargeServiceCosts = settings.ChargeServiceCosts,
                    RenewBelts = settings.RenewBelts,
                    RenewalHourUtc = settings.RenewalHourUtc,
                    DefaultManufacturingIndex = settings.DefaultManufacturingIndex,
                }
            );
            if (settings.ChargeServiceCosts)
            {
                SeedPrices(world, catalog, settings);
            }
            world.SaveChanges();
        }
    }

    internal static void ReconcileBelts(WorldDbContext world, CatalogDbContext catalog, long now)
    {
        var definitions = catalog.Definitions;
        var locations = definitions
            .BeltSystems.SelectMany(system => definitions.BeltAnchors(system))
            .ToDictionary(belt => belt.Id, belt => belt.SolarSystemId);
        // Older reconciliation treated site deposits with BeltId zero as belts.
        // SQLite assigned those deadlines row IDs, including some real belt IDs.
        string beltIds = JsonSerializer.Serialize(locations.Keys);
        world.Database.ExecuteSql($"DELETE FROM WorldBeltRenewal WHERE BeltId NOT IN (SELECT value FROM json_each({beltIds}))");
        var known = world.Set<SavedBeltRenewal>().AsNoTracking().ToDictionary(belt => belt.BeltId);
        foreach (var renewal in known.Values)
        {
            int system = locations[renewal.BeltId];
            if (renewal.SystemId != system)
            {
                world.Attach(renewal);
                renewal.SystemId = system;
            }
        }
        var populated = world
            .Set<WorldAsteroid>()
            .Where(asteroid => asteroid.BeltId > 0)
            .Select(asteroid => new BeltLocation(asteroid.BeltId, asteroid.SystemId))
            .Distinct()
            .ToArray();
        long? nextRenewal = null;
        foreach (var belt in populated)
        {
            if (known.ContainsKey(belt.BeltId) || !locations.TryGetValue(belt.BeltId, out int system) || system != belt.SystemId)
            {
                continue;
            }
            world.Add(
                new SavedBeltRenewal
                {
                    BeltId = belt.BeltId,
                    SystemId = belt.SystemId,
                    NextRenewal = nextRenewal ??= ResourceRenewalRules.Next(now, Policy(world).RenewalHourUtc),
                }
            );
        }
        world.SaveChanges();
    }

    internal static void SeedPrices(WorldDbContext world, CatalogDbContext catalog, EconomicConfiguration settings)
    {
        var prices = IndustryReferencePrices(catalog);
        foreach (var price in settings.AdjustedPrices)
        {
            if (!catalog.Definitions.Items.ContainsKey(price.TypeId))
            {
                throw new InvalidDataException($"Unknown adjusted-price type {price.TypeId}.");
            }
            prices[price.TypeId] = price.PriceIsk;
        }
        world.AddRange(prices.Select(p => new SavedAdjustedPrice { TypeId = p.Key, PriceIsk = p.Value }));
        foreach (var index in settings.ManufacturingIndices)
        {
            if (!catalog.Definitions.Systems.ContainsKey(index.SystemId))
            {
                throw new InvalidDataException($"Unknown manufacturing system {index.SystemId}.");
            }
            world.Add(new SavedManufacturingIndex { SystemId = index.SystemId, Index = index.Index });
        }
    }

    internal static Dictionary<int, decimal> IndustryReferencePrices(CatalogDbContext catalog)
    {
        var types = catalog
            .Definitions.Items.Values.Where(t => t.CategoryId == (int)InventoryCategory.Material)
            .Select(t => (long)t.Id)
            .Concat(ManufacturingCatalog.Recipes(catalog).Values.SelectMany(r => r.Materials.Select(m => m.TypeId!.Value)))
            .Concat(ReactionCatalog.Recipes(catalog).Keys.Select(id => (long)id))
            .Distinct();
        Dictionary<int, decimal> prices = [];
        foreach (var (id, definition) in catalog.Definitions.FindMany(CatalogData.Client.Types, types))
        {
            decimal? price =
                definition.BasePrice is > 0 and var value && double.IsFinite(value)
                    ? (decimal)value
                    : MarketSnapshotCatalog.Quotes.GetValueOrDefault((int)id)?.SellCents / (decimal?)MarketDefinitions.CentsPerIsk;
            if (price > 0)
            {
                prices[(int)id] = price.Value;
            }
        }
        return prices;
    }

    internal static void ReconcileIndustryPrices(WorldDbContext world, CatalogDbContext catalog)
    {
        if (!Enabled(world))
        {
            return;
        }
        var existing = world.Set<SavedAdjustedPrice>().Select(p => p.TypeId).ToHashSet();
        foreach (var (id, price) in IndustryReferencePrices(catalog).Where(p => !existing.Contains(p.Key)))
        {
            world.Add(new SavedAdjustedPrice { TypeId = id, PriceIsk = price });
        }
        world.SaveChanges();
    }

    internal static ManufacturingCharge Manufacturing(
        WorldDbContext world,
        long pilotId,
        int system,
        IReadOnlyDictionary<int, int> materials,
        long now,
        double security = 0
    ) => Manufacturing(new SqlWorldAction(world), pilotId, system, materials, now, security);

    internal static ManufacturingCharge Manufacturing(
        WorldAction world,
        long pilotId,
        int system,
        IReadOnlyDictionary<int, int> materials,
        long now,
        double security = 0,
        double facilityCostMultiplier = 1,
        decimal facilityTax = EconomicRules.NpcFacilityTax
    )
    {
        if (!Enabled(world))
        {
            return new(0, 0, 0);
        }
        long account = world.Filter<Pilot>(p => p.Id == pilotId).Select(p => p.AccountId).Single();
        bool alpha = world.Set<Account>().Find(account)!.GradeAt(now) == AccountCloneGrade.Alpha;
        return EconomicRules.ManufacturingFromClientValue(
            EconomicRules.ClientValue(
                materials,
                materials
                    .Keys.Select(id => world.Set<SavedAdjustedPrice>().Find(id))
                    .OfType<SavedAdjustedPrice>()
                    .ToDictionary(p => p.TypeId, p => p.PriceIsk)
            ),
            (double)Index(world, system, IndustryActivity.Manufacturing, now),
            alpha,
            security,
            facilityCostMultiplier: facilityCostMultiplier,
            facilityTax: facilityTax
        );
    }

    internal static ManufacturingCharge IndustryCharge(
        WorldAction world,
        long pilotId,
        int system,
        double value,
        IndustryActivity activity,
        long now,
        double security,
        double blueprintCostMultiplier = 1,
        double facilityCostMultiplier = 1,
        decimal facilityTax = EconomicRules.NpcFacilityTax
    )
    {
        if (!Enabled(world))
        {
            return new(0, 0, 0);
        }
        long account = world.Filter<Pilot>(p => p.Id == pilotId).Select(p => p.AccountId).Single();
        bool alpha = world.Set<Account>().Find(account)!.GradeAt(now) == AccountCloneGrade.Alpha;
        return EconomicRules.ManufacturingFromClientValue(
            value,
            (double)Index(world, system, activity, now),
            alpha,
            security,
            activity is IndustryActivity.ResearchMaterial or IndustryActivity.ResearchTime,
            blueprintCostMultiplier,
            facilityCostMultiplier,
            facilityTax
        );
    }

    internal static long Pay(
        WorldDbContext world,
        long pilot,
        long counterparty,
        long context,
        WalletEntryType kind,
        long cents,
        long now
    ) => Pay(new SqlWorldAction(world), pilot, counterparty, context, kind, cents, now);

    internal static long Pay(WorldAction world, long pilot, long counterparty, long context, WalletEntryType kind, long cents, long now)
    {
        var wallet = world.Set<PilotWallet>().Find(pilot) ?? world.Add(new PilotWallet { PilotId = pilot }).Entity;
        if (cents < 0 || wallet.Cents < cents)
        {
            throw new InvalidDataException("You do not have enough ISK to pay this service charge.");
        }
        wallet.Cents = checked(wallet.Cents - cents);
        if (cents > 0)
        {
            world.Add(
                new SavedServicePayment
                {
                    PilotId = pilot,
                    CounterpartyId = counterparty,
                    ContextId = context,
                    Kind = kind,
                    AmountCents = -cents,
                    BalanceCents = wallet.Cents,
                    Time = now,
                }
            );
        }
        return wallet.Cents;
    }

    internal static long? PayFacilityTax(
        WorldAction world,
        int corporation,
        long payer,
        long context,
        WalletEntryType kind,
        long cents,
        long now
    ) => cents > 0 ? CorporationWalletStore.Pay(world, corporation, payer, context, kind, cents, now) : null;
}
