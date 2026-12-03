using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using Eden.Data.Catalog;
using Eden.Data.Catalog.Market;
using Eden.Data.World.Corporations;
using Eden.Data.World.Economy;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Agents;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Redemption;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Market;

[Injectable]
internal sealed partial class PilotLoyaltyStore(WorldDatabase database, TimeProvider clock) : IPilotLoyaltyStore, IResourceWarsStores
{
    private const int ImperialCrusade = 1000179;
    private const int StateProtectorate = 1000180;
    private const int FederalDefenseUnion = 1000181;
    private const int TribalLiberationForce = 1000182;

    // Build 3662168 loyaltypoints.lpUtil and inventorycommon.const.
    private const int FulcrumZarzakh = 60015187;
    private const int MalakimZealots = 1000436;
    private const int CommandoGuri = 1000437;

    // Build 3662168 resourcewars.common.const and rwService high-security store eligibility.
    private const int ImperialWarReserves = 1000283;
    private const int StateMilitaryStockpile = 1000284;
    private const int FederalStrategicMateriel = 1000285;
    private const int RepublicFleetOrdnance = 1000286;
    private const int OuterRingExcavations = 1000129;
    private const int OuterRingDevelopment = 1000270;
    private const int OuterRingProspecting = 1000271;
    private const int OreTechnologies = 1000276;
    private const int FrostlineLaboratories = 1000277;
    private const int ShipEmblemGroup = 4471;

    private static readonly LoyaltyOfferSnapshot Snapshot = Load();
    private static readonly IReadOnlyDictionary<int, LoyaltyOfferDefinition> Definitions = Snapshot.Offers.ToDictionary(offer => offer.Id);
    private static readonly CatalogDefinition<FrozenDictionary<int, ShipEmblemLicense>> Emblems = new(
        "loyalty-store-ship-emblems",
        LoadEmblems
    );

    private static FrozenDictionary<int, ShipEmblemLicense> LoadEmblems(CatalogDbContext catalog, int unused) =>
        catalog
            .Definitions.Pin(CatalogData.Client.Shipcosmeticlicenses)
            .Values.Where(record =>
                record.ShipTypeID is > 0 and <= int.MaxValue
                && record.ShipCosmeticLicenseTypeID is > 0 and <= int.MaxValue
                && record.CosmeticType is (long)ShipEmblemKind.Corporation or (long)ShipEmblemKind.Alliance
                && catalog.Definitions.Items.GetValueOrDefault((int)record.ShipTypeID.Value)?.CategoryId == (int)InventoryCategory.Ship
                && catalog.Definitions.Items.GetValueOrDefault((int)record.ShipCosmeticLicenseTypeID.Value)?.GroupId == ShipEmblemGroup
            )
            .ToFrozenDictionary(
                record => (int)record.ShipCosmeticLicenseTypeID!.Value,
                record => new ShipEmblemLicense((int)record.ShipTypeID!.Value, (ShipEmblemKind)record.CosmeticType!.Value)
            );

    private static LoyaltyOfferSnapshot Load()
    {
        using var stream =
            typeof(PilotLoyaltyStore).Assembly.GetManifestResourceStream("Eden.World.LoyaltyOffers.json")
            ?? throw new InvalidDataException("Missing loyalty store offers.");
        return JsonSerializer.Deserialize<LoyaltyOfferSnapshot>(stream, JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Invalid loyalty store offers.");
    }

    private static CatalogStationDefinition Station(WorldAction world, CatalogDbContext catalog, long pilotId)
    {
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Unknown loyalty store customer.");
        var station = catalog.Definitions.FindStation(pilot.ActiveShip.StationId);
        if (
            pilot.ActiveShip is not { Position: null, StructureId: null }
            || station is null
            || (station.Id != FulcrumZarzakh && !StationCapabilities.Has(catalog, station.OperationId, StationService.LoyaltyStore))
        )
        {
            throw new InvalidDataException("Use a loyalty point store at your current NPC station while docked.");
        }
        return station;
    }

    public void CheckStation(long pilotId, int stationId)
    {
        using CatalogDbContext catalog = new(database.CatalogPath);
        WorldActionScope.Inspect(
            database,
            world =>
            {
                if (Station(world, catalog, pilotId).Id != stationId)
                {
                    throw new InvalidDataException("Use your current station's loyalty store.");
                }
            }
        );
    }

    private IReadOnlyList<LoyaltyOffer> Offers(CatalogDbContext catalog, int corporationId, int? offerId = null)
    {
        if (!catalog.Definitions.NpcCorporations.ContainsKey(corporationId))
        {
            throw new InvalidDataException("Choose a known NPC loyalty point issuer.");
        }
        return StoreDefinitions(catalog, corporationId)
            .Where(offer => (offerId is null || offer.Id == offerId) && Supported(catalog, corporationId, offer))
            .Select(offer => new LoyaltyOffer(
                offer.Id,
                corporationId,
                offer.TypeId,
                offer.Quantity,
                offer.LpCost,
                offer.IskCents,
                offer.RequiredItems,
                offer.AnalysisKredits
            ))
            .ToArray();
    }

    private IEnumerable<LoyaltyOfferDefinition> StoreDefinitions(CatalogDbContext catalog, int corporationId)
    {
        if (!Snapshot.Stores.TryGetValue(corporationId, out var offerIds))
        {
            return [];
        }
        var offers = offerIds.Select(id => Definitions[id]);
        if (!database.Settings.Economy.EmpireLpDatacores)
        {
            return offers;
        }
        int militia = catalog.Read(CatalogData.Client.Npccorporations, corporationId)?.FactionID switch
        {
            (int)NpcEmpireFaction.Amarr => ImperialCrusade,
            (int)NpcEmpireFaction.Caldari => StateProtectorate,
            (int)NpcEmpireFaction.Gallente => FederalDefenseUnion,
            (int)NpcEmpireFaction.Minmatar => TribalLiberationForce,
            _ => 0,
        };
        if (militia == corporationId || !Snapshot.Stores.TryGetValue(militia, out var militiaOfferIds))
        {
            return offers;
        }
        // Share the same-empire militia's datacore bundles and pricing, and keep any issuer's existing datacore offer.
        var offeredTypes = offers.Select(offer => offer.TypeId).ToHashSet();
        return offers.Concat(
            militiaOfferIds
                .Select(id => Definitions[id])
                .Where(offer =>
                    !offeredTypes.Contains(offer.TypeId)
                    && catalog.Definitions.Items.GetValueOrDefault(offer.TypeId)?.GroupId == ResearchRules.DatacoreGroup
                    && catalog.Read(CatalogData.Client.Types, (long)offer.TypeId)?.Published == 1
                )
        );
    }

    private static bool Supported(CatalogDbContext catalog, int corporationId, LoyaltyOfferDefinition offer)
    {
        // The snapshot's blueprint quantity is the run count of one licensed copy.
        // Physical SKIN licenses use the same catalog identity as native activation.
        return catalog.Definitions.Items.GetValueOrDefault(offer.TypeId) is { } type
            && (
                (InventoryCategory)type.CategoryId switch
                {
                    InventoryCategory.Blueprint => offer.Quantity > 0 && ManufacturingCatalog.Recipes(catalog).ContainsKey(offer.TypeId),
                    InventoryCategory.ShipSkin => PilotShipSkinLicenseStore.IsPublishedShipLicense(catalog, type.Id),
                    InventoryCategory.Personalization => corporationId == CurrencyRewardRules.ParagonCorporation
                        && offer.Quantity == 1
                        && catalog.Definitions.GlobalDefinition(Emblems).ContainsKey(type.Id),
                    InventoryCategory.SpecialEditionAssets => CrateRules.IsScanningCrate(type.Id),
                    var category => RedemptionRules.Deliverable(category)
                        || Eden.Gameplay.FactionWarfare.MilitiaObjectiveRules.IsDeployable(type.Id),
                }
            )
            && offer.RequiredItems.All(item => catalog.Definitions.Items.ContainsKey(item.TypeId));
    }

    public IReadOnlyList<LoyaltyOffer> Offers(long pilotId, int corporationId)
    {
        if (!WorldActionScope.Inspect(database, world => world.PilotExists(pilotId)))
        {
            throw new InvalidDataException("Unknown loyalty store customer.");
        }
        using CatalogDbContext catalog = new(database.CatalogPath);
        return Offers(catalog, corporationId);
    }

    private static bool HasIssuer(CatalogDbContext catalog, CatalogStationDefinition station, int corporationId)
    {
        if (station.Id == FulcrumZarzakh)
        {
            return corporationId is MalakimZealots or CommandoGuri;
        }
        if (station.OwnerId == corporationId)
        {
            return true;
        }
        // Those issuers share their full ESI inventory with Outer Ring Excavations but have no pinned stations.
        if (
            station.OwnerId == OuterRingExcavations
            && corporationId is OuterRingDevelopment or OuterRingProspecting or OreTechnologies or FrostlineLaboratories
        )
        {
            return true;
        }
        if (corporationId is not (ImperialWarReserves or StateMilitaryStockpile or FederalStrategicMateriel or RepublicFleetOrdnance))
        {
            return false;
        }
        var politics = catalog.SystemPolitics(station.SolarSystemId);
        return politics.Security >= CrimewatchRules.HighSecurity
            && (corporationId, politics.FactionId) switch
            {
                (ImperialWarReserves, (int)NpcEmpireFaction.Amarr) => true,
                (StateMilitaryStockpile, (int)NpcEmpireFaction.Caldari) => true,
                (FederalStrategicMateriel, (int)NpcEmpireFaction.Gallente) => true,
                (RepublicFleetOrdnance, (int)NpcEmpireFaction.Minmatar) => true,
                _ => false,
            };
    }

    public LoyaltyPurchase Purchase(long pilotId, int corporationId, int offerId, int count, bool corporate = false)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var station = Station(world, catalog, pilotId);
        if (!HasIssuer(catalog, station, corporationId))
        {
            throw new InvalidDataException("Purchase from a loyalty store at your current station.");
        }
        var offer =
            Offers(catalog, corporationId, offerId).SingleOrDefault()
            ?? throw new InvalidDataException("This offer is not available from this loyalty store.");
        var rewardCategory = (InventoryCategory)catalog.RequireItem(offer.TypeId).CategoryId;
        var emblem =
            rewardCategory == InventoryCategory.Personalization ? catalog.Definitions.GlobalDefinition(Emblems)[offer.TypeId] : null;
        if (emblem is not null && (count != 1 || world.Set<SavedShipEmblemLicense>().Find(pilotId, offer.TypeId) is not null))
        {
            throw new InvalidDataException("A ship emblem can be purchased only once per pilot.");
        }
        if (corporate && corporationId == CurrencyRewardRules.ParagonCorporation)
        {
            throw new InvalidDataException("This loyalty offer requires your personal wallet.");
        }
        if (rewardCategory == InventoryCategory.ShipSkin && world is not EconomyTransaction)
        {
            throw new InvalidDataException("Loyalty-store SKIN purchases require the resident world.");
        }
        var cost = LoyaltyStoreRules.Cost(offer, count);
        var owner = corporate ? CorporationRoleStore.Current(world, pilotId) : null;
        if (owner is not null && !CorporationRoleStore.Has(world, pilotId, owner, CorporationRole.Director))
        {
            throw new InvalidDataException("Corporation loyalty store purchases require CEO or Director access.");
        }
        int? key = owner is null ? null : CorporationWalletStore.SelectedKey(world, pilotId, owner);
        var loyalty = corporate ? null : world.Set<SavedLoyaltyBalance>().Find(pilotId, corporationId);
        var corporateLoyalty = owner is null ? null : world.Set<SavedCorporationLoyaltyBalance>().Find(owner.Id, corporationId);
        var wallet = corporate ? null : world.Set<PilotWallet>().Find(pilotId);
        var kreditWallet = cost.AnalysisKredits == 0 ? null : world.Set<SavedAnalysisKreditWallet>().Find(pilotId);
        long pointsBefore = corporate ? corporateLoyalty?.Points ?? 0 : loyalty?.Points ?? 0;
        long balanceBefore = owner is null ? wallet?.Cents ?? 0 : CorporationWalletStore.ReadBalance(world, owner, key!.Value);
        LoyaltyStoreRules.CheckFunds(pointsBefore, balanceBefore, cost, kreditWallet?.Balance ?? 0);
        OwnedItem[] stacks =
            cost.RequiredItems.Count == 0
                ? []
                : world
                    .Filter<OwnedItem>(item =>
                        item.OwnerId == pilotId
                        && item.LocationId == station.Id
                        && item.FlagId == (int)InventoryFlag.Hangar
                        && !item.Singleton
                        && item.Quantity > 0
                    )
                    .OrderBy(item => item.Id)
                    .ToArray();
        foreach (var required in cost.RequiredItems)
        {
            if (stacks.Where(item => item.TypeId == required.TypeId).Sum(item => (long)item.Quantity) < required.Quantity)
            {
                throw new InvalidDataException("Required items must be in your personal Item Hangar at this station.");
            }
        }
        List<InventoryChange> changes = [];
        foreach (var required in cost.RequiredItems)
        {
            int remaining = required.Quantity;
            foreach (var item in stacks.Where(item => item.TypeId == required.TypeId))
            {
                if (remaining == 0)
                {
                    break;
                }
                var previous = PilotInventoryStore.Read(catalog, item);
                int consumed = Math.Min(remaining, item.Quantity);
                item.Quantity -= consumed;
                remaining -= consumed;
                changes.Add(new(previous with { Quantity = item.Quantity }, previous));
                if (item.Quantity == 0)
                {
                    world.Remove(item);
                }
            }
        }
        if (emblem is not null)
        {
            world.Add(
                new SavedShipEmblemLicense
                {
                    PilotId = pilotId,
                    LicenseTypeId = offer.TypeId,
                    HullTypeId = emblem.HullTypeId,
                    Kind = emblem.Kind,
                }
            );
        }
        else if (rewardCategory == InventoryCategory.Blueprint)
        {
            long first = InventoryPersistence.NextId(world);
            for (int index = 0; index < count; index++)
            {
                var copy = new OwnedItem
                {
                    Id = checked(first + index),
                    TypeId = offer.TypeId,
                    OwnerId = pilotId,
                    LocationId = station.Id,
                    FlagId = (int)InventoryFlag.Hangar,
                    Quantity = 1,
                    Singleton = true,
                    BlueprintRuns = offer.Quantity,
                };
                world.Add(copy);
                changes.Add(new(PilotInventoryStore.Read(catalog, copy), null));
            }
        }
        else
        {
            changes.Add(
                InventoryPersistence.MergeOutput(
                    world,
                    catalog,
                    pilotId,
                    station.Id,
                    (int)InventoryFlag.Hangar,
                    offer.TypeId,
                    cost.Quantity
                )
            );
        }
        if (loyalty is not null)
        {
            loyalty.Points -= cost.Points;
        }
        if (wallet is not null)
        {
            wallet.Cents -= cost.IskCents;
        }
        if (corporateLoyalty is not null)
        {
            corporateLoyalty.Points -= cost.Points;
        }
        if (kreditWallet is not null)
        {
            kreditWallet.Balance -= cost.AnalysisKredits;
        }
        long now = clock.GetUtcNow().UtcDateTime.ToFileTimeUtc();
        if (owner is not null)
        {
            CorporationWalletStore.WriteBalance(world, owner, key!.Value, balanceBefore - cost.IskCents);
            CorporationWalletStore.AddEntry(
                world,
                owner.Id,
                key.Value,
                now,
                corporationId,
                -cost.IskCents,
                balanceBefore - cost.IskCents,
                WalletEntryType.LoyaltyStore,
                offerId,
                "Loyalty point store purchase"
            );
        }
        else
        {
            world.Add(
                new SavedServicePayment
                {
                    PilotId = pilotId,
                    CounterpartyId = corporationId,
                    ContextId = offerId,
                    Kind = WalletEntryType.LoyaltyStore,
                    AmountCents = -cost.IskCents,
                    BalanceCents = balanceBefore - cost.IskCents,
                    Time = now,
                }
            );
        }
        transaction.Commit();
        return new(
            pointsBefore,
            pointsBefore - cost.Points,
            balanceBefore - cost.IskCents,
            changes,
            owner?.Id,
            key,
            cost.AnalysisKredits > 0,
            emblem
        );
    }

    public LoyaltyExchange ExchangeConcord(long pilotId, int corporationId, long points)
    {
        using WorldActionScope transaction = new(database, new(pilots: [pilotId]));
        var world = transaction.World;
        using CatalogDbContext catalog = new(database.CatalogPath);
        var pilot = world.Pilots.Find(pilotId);
        if (
            pilot is null
            || pilot.ActiveShip is not { Position: null, StructureId: null }
            || catalog.Definitions.FindStation(pilot.ActiveShip.StationId) is not { } station
            || !catalog.Definitions.NpcCorporations.ContainsKey(station.OwnerId)
        )
        {
            throw new InvalidDataException("Exchange personal CONCORD loyalty points while docked at an NPC station.");
        }
        var rates = catalog.Read(CatalogData.Client.Npccorporations, (long)LoyaltyStoreRules.ConcordCorporation)?.ExchangeRates;
        if (
            !catalog.Definitions.NpcCorporations.ContainsKey(corporationId)
            || rates?.GetValueOrDefault(corporationId.ToString(CultureInfo.InvariantCulture)) is not > 0
            || corporationId == LoyaltyStoreRules.ConcordCorporation
        )
        {
            throw new InvalidDataException("CONCORD LP cannot be exchanged for this corporation.");
        }
        // The pinned FSD stores 0.8/0.4 as single-precision values. Recover the
        // decimal policy rate before rounding the required source LP upward.
        decimal rate = decimal.Round((decimal)rates[corporationId.ToString(CultureInfo.InvariantCulture)], 7);
        long cost = LoyaltyStoreRules.ExchangeCost(points, rate);
        var source = world.Set<SavedLoyaltyBalance>().Find(pilotId, LoyaltyStoreRules.ConcordCorporation);
        var destination = world.Set<SavedLoyaltyBalance>().Find(pilotId, corporationId);
        long before = destination?.Points ?? 0;
        if (source is null || source.Points < cost || before < 0 || before > long.MaxValue - points)
        {
            throw new InvalidDataException("Insufficient CONCORD LP or the destination balance is too large.");
        }
        long sourceBefore = source.Points;
        destination ??= world.Add(new SavedLoyaltyBalance { PilotId = pilotId, IssuerCorporationId = corporationId }).Entity;
        source.Points -= cost;
        destination.Points += points;
        transaction.Commit();
        return new(sourceBefore, source.Points, before, destination.Points);
    }
}
