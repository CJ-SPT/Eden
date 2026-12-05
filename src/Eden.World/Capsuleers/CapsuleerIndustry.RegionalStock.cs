using Eden.Data.Catalog;
using Eden.Data.World.Alliances;
using Eden.Data.World.Capsuleers;
using Eden.Data.World.Characters;
using Eden.Data.World.Combat;
using Eden.Data.World.Corporations;
using Eden.Data.World.Industry;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Data.World.Sovereignty;
using Eden.Gameplay.Alliances;
using Eden.Gameplay.Capsuleers;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Industry;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Ships;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Docking;
using Eden.World.Fittings;
using Eden.World.Industry;
using Eden.World.Inventory;
using Eden.World.Market;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Sovereignty;
using Replacement = Eden.Gameplay.Capsuleers.CapsuleerReplacementRules;
using Rules = Eden.Gameplay.Capsuleers.CapsuleerRegionalStockRules;

namespace Eden.World.Capsuleers;

internal sealed partial class CapsuleerIndustry
{
    internal Collection? PlanRegionalStock(
        EconomyTransaction world,
        CatalogDbContext catalog,
        LiveWorld live,
        DockedPilot courier,
        IReadOnlySet<int> avoided,
        long now
    ) => PlanRegionalStock(world, catalog, live, courier, avoided, now, out _);

    internal Collection? PlanRegionalStock(
        EconomyTransaction world,
        CatalogDbContext catalog,
        LiveWorld live,
        DockedPilot courier,
        IReadOnlySet<int> avoided,
        long now,
        out RegionalStockPriceBlock? priceBlock,
        int emptySupplier = 0,
        bool reagentsOnly = false
    )
    {
        priceBlock = null;
        if (
            !world.Settings.Capsuleers.IndustryRoutine.RegionalProcurement
            || (HullClass)courier.ShipGroupId
                is not (HullClass.Hauler or HullClass.BlockadeRunner or HullClass.DeepSpaceTransport or HullClass.Freighter)
            || Employer(world, courier.PilotId, courier.CorpId) is not { BalanceCents: > 0 } buyer
            || courier.StationId != buyer.StationId
            || !PilotMarketStore.HasSupplyListingSlot(world, catalog, courier.PilotId)
        )
        {
            return null;
        }
        var members = world.Filter<Pilot>(pilot => pilot.CorporationId == buyer.Id).ToArray();
        if (
            members.Any(pilot =>
                world.Set<SavedCapsuleerSuspension>().Find(pilot.Id) is null && ActiveSupplyRun(live, pilot, world) is not null
            )
        )
        {
            return null;
        }
        var recoveryStations = members
            .Where(pilot => pilot.ActiveShip.TypeId == FleetDefinitions.CapsuleType && pilot.ActiveShip.Position is null)
            .Select(pilot => pilot.ActiveShip.DockedLocationId)
            .Where(station => station != buyer.StationId && station is > 0 and <= int.MaxValue)
            .Distinct()
            .Order()
            .Select(station => (int)station);
        var organization = CapsuleerCorporations.Organization(world, buyer.CeoId);
        var forward = reagentsOnly
            ? null
            : FindForwardDepot(world, catalog, live, courier, buyer, members, avoided, organization.ForwardDepot);
        var destinations = reagentsOnly
            ? [buyer.StationId]
            : recoveryStations.Append(forward?.StationId ?? buyer.StationId).Append(buyer.StationId).Distinct();
        foreach (int destination in destinations)
        {
            var forwardAtDestination = forward?.StationId == destination ? forward : null;
            if (
                catalog.Definitions.Stations.TryGetValue(destination, out var station)
                && PlanRegionalDelivery(
                    world,
                    catalog,
                    live,
                    courier,
                    buyer,
                    station,
                    members,
                    avoided,
                    now,
                    emptySupplier,
                    reagentsOnly,
                    forwardAtDestination,
                    ref priceBlock
                )
                    is { } pickup
            )
            {
                if (forwardAtDestination is not null && forwardAtDestination != organization.ForwardDepot)
                {
                    CapsuleerCorporations.SaveOrganization(world, buyer.CeoId, organization with { ForwardDepot = forwardAtDestination });
                }
                return pickup;
            }
        }
        return null;
    }

    private Collection? PlanRegionalDelivery(
        EconomyTransaction world,
        CatalogDbContext catalog,
        LiveWorld live,
        DockedPilot courier,
        SavedCorporation buyer,
        CatalogStationDefinition delivery,
        Pilot[] members,
        IReadOnlySet<int> avoided,
        long now,
        int emptySupplier,
        bool reagentsOnly,
        CapsuleerForwardDepot? forward,
        ref RegionalStockPriceBlock? priceBlock
    )
    {
        bool headquarters = delivery.Id == buyer.StationId;
        var targets = reagentsOnly ? [] : FleetStockTargets(world, catalog, buyer.Id, delivery.Id, headquarters, members, now);
        if (forward is not null && world.Pilots.Find(forward.PilotId) is { } anchor)
        {
            targets = targets
                .Concat(ForwardDepotParts(world, catalog, anchor))
                .GroupBy(part => part.TypeId)
                .Select(group => group.MaxBy(part => part.Quantity)!)
                .ToArray();
        }
        if (headquarters && CapsuleerAlliances.SovereigntyExecutorAlliance(world, buyer.Id) is int alliance)
        {
            targets = targets
                .Concat(ReagentStockTargets(world, catalog, live, courier, buyer.Id, alliance, members, avoided, now))
                .GroupBy(part => part.TypeId)
                .Select(group => group.MaxBy(part => part.Quantity)!)
                .ToArray();
        }
        if (targets.Length == 0)
        {
            return null;
        }
        var stock = DepotStacks(world, buyer.Id, delivery.Id).ToLookup(item => item.TypeId);
        var production = world
            .Filter<IndustryJob>(job => job.OutputCorporationId == buyer.Id)
            .Where(job =>
                job.Status == IndustryJobStatus.Installed
                && job.Activity == IndustryActivity.Manufacturing
                && job.OutputFlagId == CorporationStorageRules.MarketDeliveriesFlag
                && (job.OutputLocationId ?? job.StationId) == delivery.Id
            )
            .ToLookup(job => job.ProductTypeId);
        var pending = world
            .Filter<SavedPersonalOrder>(order => order.CorporationId == buyer.Id)
            .Where(order => order.Bid && order.StationId == delivery.Id && order.Status == PersonalOrderStatus.Open && order.Expires > now)
            .ToLookup(order => order.TypeId);
        var shortages = targets
            .Select(part =>
                part with
                {
                    Quantity = (int)
                        Math.Max(
                            0,
                            part.Quantity
                                - stock[part.TypeId].Sum(item => (long)item.Quantity)
                                - production[part.TypeId].Sum(job => (long)job.OutputQuantity)
                                - pending[part.TypeId].Sum(order => (long)order.Remaining)
                        ),
                }
            )
            .Where(part => part.Quantity > 0)
            .ToArray();
        if (shortages.Length == 0)
        {
            return null;
        }

        var routine = world.Settings.Capsuleers.IndustryRoutine;
        var destinations = RegionalStockSources(world, catalog, courier.PilotId, buyer, delivery, shortages, now, out var rejectedQuote);
        priceBlock ??= rejectedQuote;
        return destinations
            .Where(source => source.Key != emptySupplier)
            .Select(source =>
            {
                var route = CapsuleerTrafficRoutes.ToStation(
                    catalog,
                    courier.StationId,
                    source.Key,
                    (HullClass)courier.ShipGroupId,
                    avoided,
                    routine.RegionalSupplierJumps,
                    policy: world.Settings.Capsuleers
                );
                var returning = CapsuleerTrafficRoutes.ToStation(
                    catalog,
                    source.Key,
                    delivery.Id,
                    (HullClass)courier.ShipGroupId,
                    avoided,
                    routine.RegionalSupplierJumps,
                    policy: world.Settings.Capsuleers
                );
                var purchases =
                    route is null || returning is null
                        ? []
                        : RegionalStockBudget(
                            world,
                            catalog,
                            courier,
                            buyer,
                            source.Key,
                            shortages.Where(part => source.Value.ContainsKey(part.TypeId)).Select(part => source.Value[part.TypeId])
                        );
                return (Route: route, Purchases: purchases);
            })
            .Where(pickup => pickup.Purchases.Length > 0)
            .OrderByDescending(pickup => pickup.Purchases.Length)
            .ThenBy(pickup => pickup.Route!.Systems.Length)
            .ThenBy(pickup => pickup.Route!.DestinationStationId)
            .Select(pickup => new Collection(
                new(buyer.Id, 0)
                {
                    RegionalStock = new(buyer.StationId, pickup.Route!.DestinationStationId, pickup.Purchases)
                    {
                        DeliveryStation = headquarters ? null : delivery.Id,
                        PlannedMaximumJumps = routine.RegionalSupplierJumps == Rules.MaximumJumps ? null : routine.RegionalSupplierJumps,
                        PlannedBidSeconds =
                            routine.RegionalBidSeconds == (int)Rules.BidWindow.TotalSeconds ? null : routine.RegionalBidSeconds,
                    },
                },
                pickup.Route!
            ))
            .FirstOrDefault();
    }

    private static IEnumerable<ReplacementPart> ReagentStockTargets(
        WorldAction world,
        CatalogDbContext catalog,
        LiveWorld live,
        DockedPilot courier,
        int corporation,
        int alliance,
        IReadOnlyList<Pilot> members,
        IReadOnlySet<int> avoided,
        long now
    )
    {
        var holdings = world
            .Filter<SavedSovereigntyClaim>(claim => claim.AllianceId == alliance)
            .Where(claim => claim.CorporationId == corporation)
            .AsEnumerable()
            .Where(claim => HasConfiguredSovereigntyUpgrades(world, claim.HubId))
            .ToArray();
        if (holdings.Length == 0)
        {
            return [];
        }
        Dictionary<(long Hub, int System, int Type), long> deliveries = [];
        foreach (var member in members)
        {
            if (
                world.Set<SavedCapsuleerSuspension>().Find(member.Id) is not null
                || HaulerCheckpoint.Read(world, live, member.Id)
                    is not { SovereigntyExpedition: { Duty: SovereigntyDuty.ReagentDelivery, Returning: false, HubId: long hub } trip } work
                || work.ShipId != member.ActiveShipId
                || trip.AllianceId != alliance
                || trip.CorporationId != corporation
                || trip.CargoQuantity <= 0
                || world.Set<OwnedItem>().Find(trip.CargoId) is not { Singleton: false, FlagId: (int)InventoryFlag.Cargo } cargo
                || cargo.OwnerId != member.Id
                || cargo.LocationId != work.ShipId
                || cargo.Quantity <= 0
            )
            {
                continue;
            }
            var key = (hub, trip.TargetSystemId, cargo.TypeId);
            deliveries[key] = deliveries.GetValueOrDefault(key) + Math.Min(trip.CargoQuantity, cargo.Quantity);
        }

        Dictionary<int, long> demand = [];
        foreach (var claim in holdings)
        {
            if (
                CapsuleerTrafficRoutes.ToClaimSystem(
                    catalog,
                    courier.StationId,
                    claim.SystemId,
                    (HullClass)courier.ShipGroupId,
                    avoided,
                    world.Settings.Capsuleers.OrganizationRoutine.SovereigntySupplyMaximumJumps,
                    policy: world.Settings.Capsuleers
                )
                is null
            )
            {
                continue;
            }
            foreach (var shortage in SovereigntyReagentShortfalls(world, catalog, claim, now))
            {
                long inbound = deliveries.GetValueOrDefault((claim.HubId, claim.SystemId, shortage.TypeId));
                long missing = Math.Max(0, shortage.Quantity - inbound);
                if (missing > 0)
                {
                    demand[shortage.TypeId] = Math.Min(int.MaxValue, demand.GetValueOrDefault(shortage.TypeId) + missing);
                }
            }
        }

        return demand
            .OrderBy(part => part.Key)
            .Where(part => IsMarketSupply(catalog, part.Key))
            .Select(part => new ReplacementPart(part.Key, (int)part.Value));
    }

    private static ReplacementPart[] FleetStockTargets(
        EconomyTransaction world,
        CatalogDbContext catalog,
        int corporation,
        int station,
        bool headquarters,
        Pilot[] members,
        long now
    )
    {
        Dictionary<int, int> reserve = [];
        Dictionary<int, long> recovery = [];
        Dictionary<int, long> attrition = [];
        bool sovereignty = headquarters && CapsuleerAlliances.SovereigntyExecutorAlliance(world, corporation).HasValue;
        foreach (var pilot in members)
        {
            if (
                world.Set<SavedCapsuleerAgent>().Find(pilot.Id) is not { } agent
                || world.Set<SavedCapsuleerSuspension>().Find(pilot.Id) is not null
            )
            {
                continue;
            }

            if (pilot.ActiveShip.TypeId != FleetDefinitions.CapsuleType)
            {
                if (!headquarters)
                {
                    continue;
                }
                var fit = ActiveKit(world, catalog, pilot);
                if (catalog.FittingType(fit.HullTypeId) is { } hull && HullCatalog.CanAssemble(catalog, hull, hull.CategoryId))
                {
                    foreach (var part in fit.Parts())
                    {
                        reserve[part.TypeId] = Math.Max(reserve.GetValueOrDefault(part.TypeId), part.Quantity);
                    }
                    if (sovereignty && EntosisFuelReserve(catalog, fit) is { } fuel)
                    {
                        reserve[fuel.TypeId] = Math.Max(reserve.GetValueOrDefault(fuel.TypeId), fuel.Quantity);
                    }
                }
                continue;
            }

            if (
                pilot.ActiveShip.DockedLocationId != station
                || ReplacementLoss(world, catalog, pilot.Id, pilot.ActiveShipId) is not { } loss
            )
            {
                continue;
            }
            var hangar = Hangar(world, pilot.Id, station).ToLookup(item => item.TypeId);
            var needed = ReadyKits(catalog, loss.TypeId, agent.Career, LostKit(catalog, loss))
                .Select(kit => (Kit: kit, Parts: kit.Parts()))
                .Where(fit => CanReplaceKit(world, catalog, pilot.Id, agent.Career, fit.Kit, fit.Parts))
                .Select(fit => MissingParts(fit.Parts, hangar))
                .FirstOrDefault(parts => parts.All(part => IsMarketSupply(catalog, part.TypeId)));
            if (needed is null)
            {
                continue;
            }
            foreach (var part in needed)
            {
                recovery[part.TypeId] = recovery.GetValueOrDefault(part.TypeId) + part.Quantity;
            }
        }
        if (headquarters)
        {
            var losses = RecentFleetLosses(world, corporation, members, now)
                .GroupBy(loss => loss.TypeId)
                .SelectMany(hull =>
                    hull.OrderByDescending(loss => loss.Time).ThenByDescending(loss => loss.ShipId).Take(Rules.MaximumLossesPerHull)
                );
            foreach (var loss in losses)
            {
                if (LostKit(catalog, loss) is not { } kit || kit.OnlineSlots.Count == 0)
                {
                    continue;
                }

                var parts = kit.Parts();
                if (!SupportedKit(catalog, kit, parts) || parts.Any(part => !IsMarketSupply(catalog, part.TypeId)))
                {
                    continue;
                }
                foreach (var part in parts)
                {
                    attrition[part.TypeId] = attrition.GetValueOrDefault(part.TypeId) + part.Quantity;
                }
                if (sovereignty && EntosisFuelReserve(catalog, kit) is { } fuel)
                {
                    attrition[fuel.TypeId] = attrition.GetValueOrDefault(fuel.TypeId) + fuel.Quantity;
                }
            }
        }

        return recovery
            .Keys.Concat(reserve.Keys)
            .Concat(attrition.Keys)
            .Distinct()
            .Where(type => IsMarketSupply(catalog, type))
            .OrderByDescending(type => recovery.ContainsKey(type))
            .ThenByDescending(type => attrition.ContainsKey(type))
            .ThenBy(type => type)
            .Select(type => new ReplacementPart(
                type,
                (int)
                    Math.Min(
                        int.MaxValue,
                        Math.Max(
                            recovery.GetValueOrDefault(type),
                            Math.Max(reserve.GetValueOrDefault(type), attrition.GetValueOrDefault(type))
                        )
                    )
            ))
            .ToArray();
    }

    private static ReplacementPart? EntosisFuelReserve(CatalogDbContext catalog, ReplacementKit kit)
    {
        if (catalog.FittingType(kit.HullTypeId)?.GroupId == (int)HullClass.Interceptor)
        {
            return null;
        }
        var link = kit.Slots.FirstOrDefault(slot =>
            kit.OnlineSlots.Contains(slot.FlagId)
            && InventoryDefinitions.IsHighSlot(slot.FlagId)
            && EntosisCatalog.Supported(catalog, slot.TypeId)
        );
        if (link is null)
        {
            return null;
        }
        var profile = EntosisCatalog.Module(catalog.FittingAttributes(link.TypeId), 1);
        long duration = EntosisCatalog.Defense(catalog, false).Duration;
        int quantity = checked((CapsuleerHauler.RequiredExpeditionCycles(duration, profile) + 1) * profile.FuelQuantity);
        return new(profile.FuelType, quantity);
    }

    private static HashSet<int> CurrentRegionalStockTypes(CatalogDbContext catalog, out int entosisFuel)
    {
        entosisFuel = 0;
        const int link = CapsuleerAllianceRules.ExpeditionLink;
        var types = SovereigntyResourceCatalog
            .Upgrades(catalog)
            .Where(upgrade => upgrade.FuelTypeId > 0)
            .Select(upgrade => upgrade.FuelTypeId)
            .ToHashSet();
        if (EntosisCatalog.Supported(catalog, link))
        {
            entosisFuel = EntosisCatalog.Module(catalog.FittingAttributes(link), 1).FuelType;
            types.Add(entosisFuel);
        }
        return types;
    }

    private static bool IsMarketSupply(CatalogDbContext catalog, int type) =>
        catalog.Read(CatalogData.Client.Types, (long)type) is { Published: 1, MarketGroupID: > 0 };

    private Dictionary<int, Dictionary<int, MarketPurchase>> RegionalStockSources(
        EconomyTransaction world,
        CatalogDbContext catalog,
        long courier,
        SavedCorporation buyer,
        CatalogStationDefinition delivery,
        ReplacementPart[] shortage,
        long now,
        out RegionalStockPriceBlock? priceBlock
    )
    {
        priceBlock = null;
        var routine = world.Settings.Capsuleers.IndustryRoutine;
        var nearby = NearbySystems(catalog, delivery.SolarSystemId, routine.RegionalSupplierJumps);
        Dictionary<int, Dictionary<int, MarketPurchase>> stock = [];
        int entosisFuel = 0;
        var currentStock = CapsuleerAlliances.SovereigntyExecutorAlliance(world, buyer.Id) is not null
            ? CurrentRegionalStockTypes(catalog, out entosisFuel)
            : [];
        var limits = shortage.ToDictionary(part => part.TypeId, part => Replacement.LimitPrice(ReferencePrice(catalog, part.TypeId)));
        foreach (var part in shortage)
        {
            long limit = limits[part.TypeId];
            var offers = world
                .PersonalOrdersOfType(part.TypeId)
                .Where(order =>
                    !order.Bid
                    && order.CorporationId != buyer.Id
                    && order.Status == PersonalOrderStatus.Open
                    && order.Expires > now
                    && order.Remaining > 0
                    && (limit == 0 || order.PriceCents <= limit)
                    && nearby.Contains(order.SystemId)
                );
            if (part.TypeId != entosisFuel && currentStock.Contains(part.TypeId))
            {
                foreach (
                    var station in offers
                        .Where(offer => offer.PilotId != courier && offer.StationId <= int.MaxValue)
                        .GroupBy(offer => (int)offer.StationId)
                )
                {
                    var asks = station.OrderBy(offer => offer.PriceCents).ThenBy(offer => offer.Issued).ThenBy(offer => offer.Id);
                    if (QuoteInput(asks.Select(PilotMarketStore.ProjectPersonalOrder), part.TypeId, part.Quantity) is { } quote)
                    {
                        AddSource(station.Key, quote);
                    }
                }
                continue;
            }
            foreach (var listing in offers.Where(offer => offer.StationId <= int.MaxValue))
            {
                AddSource((int)listing.StationId, new(part.TypeId, limit > 0 ? limit : listing.PriceCents, part.Quantity));
            }
        }
        var manufactured = shortage.Where(part => !currentStock.Contains(part.TypeId) && limits[part.TypeId] > 0).ToArray();
        if (manufactured.Length == 0)
        {
            return stock;
        }
        var recipes = catalog.Definitions.GlobalDefinition(s_recipesByProduct);
        List<RegionalStockPriceBlock> rejected = [];
        foreach (int system in nearby.Where(system => system != delivery.SolarSystemId))
        {
            foreach (
                var supplier in world
                    .Filter<SavedCorporation>(row => row.SystemId == system)
                    .Where(row => row.Id != buyer.Id && row.ClosedAt == null)
                    .AsEnumerable()
                    .Where(row => CorporationMembershipStore.BotLed(world, row))
            )
            {
                if (
                    catalog.Definitions.Stations.GetValueOrDefault(supplier.StationId) is not { } facility
                    || !CanSupplyFrom(facility, allowSameRegion: false)
                    || !StationCapabilities.Has(catalog, facility.OperationId, StationService.Manufacturing)
                )
                {
                    continue;
                }
                var covered = world
                    .StationInstalledIndustryJobs(facility.Id)
                    .Where(job => job.OutputCorporationId == supplier.Id && job.Activity == IndustryActivity.Manufacturing)
                    .GroupBy(job => job.ProductTypeId)
                    .ToDictionary(group => group.Key, group => group.Sum(job => (long)job.OutputQuantity));
                foreach (var part in manufactured.Where(part => covered.GetValueOrDefault(part.TypeId) >= part.Quantity))
                {
                    AddSource(facility.Id, new(part.TypeId, limits[part.TypeId], part.Quantity));
                }
                double security = ManufacturingCatalog.Security(catalog, facility.SolarSystemId);
                foreach (
                    var producer in world
                        .Filter<Pilot>(pilot => pilot.CorporationId == supplier.Id)
                        .AsEnumerable()
                        .Where(pilot =>
                            world.Set<SavedCapsuleerAgent>().Find(pilot.Id)?.Career == CapsuleerCareer.Mining
                            && world.Set<SavedCapsuleerSuspension>().Find(pilot.Id) is null
                        )
                )
                {
                    var hangar = Hangar(world, producer.Id, supplier.StationId);
                    var blueprints = hangar.Where(item => item.BlueprintRuns != 0).ToLookup(item => item.TypeId);
                    var materials = hangar.Where(item => !item.Singleton).ToLookup(item => item.TypeId, item => (long)item.Quantity);
                    var invention = catalog.Definitions.GlobalDefinition(s_inventionByBlueprint);
                    bool science = StationCapabilities.Has(catalog, facility.OperationId, StationService.Laboratory);
                    Dictionary<int, int> skills = [];
                    foreach (
                        var part in manufactured.Where(part =>
                            stock.GetValueOrDefault(facility.Id)?.ContainsKey(part.TypeId) != true
                            && ManufacturingCatalog.Allowed(catalog, part.TypeId, security)
                        )
                    )
                    {
                        long limit = limits[part.TypeId];
                        foreach (var recipe in recipes[part.TypeId].Where(recipe => recipe.Skills.All(Qualified)))
                        {
                            var owned = blueprints[recipe.BlueprintTypeId];
                            if (
                                owned.Any(blueprint =>
                                    !BelowRegionalProductionCost(
                                        world,
                                        catalog,
                                        producer.Id,
                                        supplier.Id,
                                        facility,
                                        recipe,
                                        blueprint,
                                        materials,
                                        part,
                                        limit,
                                        security,
                                        now
                                    )
                                )
                                || !owned.Any() && science && routine.Invention && invention[recipe.BlueprintTypeId].Any(HasInventionSource)
                            )
                            {
                                AddSource(supplier.StationId, new(part.TypeId, limit, part.Quantity));
                                break;
                            }
                            if (owned.Any())
                            {
                                rejected.Add(new(supplier.StationId, part.TypeId));
                            }
                        }
                    }

                    bool Qualified(ManufacturingRequiredSkill skill)
                    {
                        if (!skills.TryGetValue(skill.TypeId, out int level))
                        {
                            level = PilotSkillReader.Level(world, catalog, producer.Id, skill.TypeId);
                            skills.Add(skill.TypeId, level);
                        }
                        return level >= skill.Level || skill == s_industryQualification;
                    }

                    bool HasInventionSource(FactoryInvention route) =>
                        route.Invention.Skills.All(Qualified)
                        && hangar
                            .Where(item => item.TypeId == route.SourceType)
                            .Any(item =>
                                route.Relic
                                    ? item.Quantity > 0
                                    : item.BlueprintRuns > 0 || item.BlueprintRuns < 0 && route.Copying?.Skills.All(Qualified) == true
                            );
                }
            }
        }
        priceBlock = rejected
            .OrderBy(quote => quote.TypeId)
            .ThenBy(quote => quote.StationId)
            .FirstOrDefault(quote => !stock.Values.Any(atStation => atStation.ContainsKey(quote.TypeId)));
        return stock;

        bool CanSupplyFrom(CatalogStationDefinition station, bool allowSameRegion) =>
            station.Id != delivery.Id
            && (allowSameRegion || delivery.Id != buyer.StationId || station.RegionId != delivery.RegionId)
            && StationCapabilities.Has(catalog, station.OperationId, StationService.Market);

        void AddSource(int id, MarketPurchase purchase)
        {
            if (
                catalog.Definitions.Stations.GetValueOrDefault(id) is not { } station
                || !CanSupplyFrom(station, currentStock.Contains(purchase.TypeId))
            )
            {
                return;
            }
            if (!stock.TryGetValue(id, out var types))
            {
                types = [];
                stock.Add(id, types);
            }
            if (!types.TryGetValue(purchase.TypeId, out var current) || purchase.LimitPriceCents < current.LimitPriceCents)
            {
                types[purchase.TypeId] = purchase;
            }
        }
    }

    private static MarketPurchase[] RegionalStockBudget(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot courier,
        SavedCorporation buyer,
        int station,
        IEnumerable<MarketPurchase> shortages
    )
    {
        long budget = world.Settings.Capsuleers.IndustryRoutine.RegionalBudget(buyer.BalanceCents);
        if (CapsuleerAlliances.SovereigntyExecutorAlliance(world, buyer.Id) is int alliance)
        {
            int members = world.Filter<SavedAllianceMember>(row => row.AllianceId == alliance).Count();
            if (!CapsuleerAlliances.CanFund(world, buyer, members, budget))
            {
                budget = CapsuleerAlliances.CanFund(world, buyer, members, 0)
                    ? Math.Min(budget, buyer.BalanceCents - AllianceBillingRules.Amount(members))
                    : 0;
            }
        }
        double free = FreeFreightVolume(world, catalog, courier);
        List<MarketPurchase> purchases = [];
        foreach (var part in shortages)
        {
            long price = part.LimitPriceCents;
            double volume = PilotInventoryStore.Volume(catalog, part.TypeId);
            if (price <= 0 || volume <= 0 || !IsMarketSupply(catalog, part.TypeId))
            {
                continue;
            }
            int units = (int)Math.Min(part.Quantity, Math.Min(budget / price, Math.Max(0, Math.Floor(free / volume))));
            if (units <= 0)
            {
                continue;
            }
            long fee = PilotMarketStore.SupplyBrokerFee(world, catalog, courier.PilotId, station, price, units);
            if (budget - price * units < fee)
            {
                units = fee < budget ? (int)Math.Min(units, (budget - fee) / price) : 0;
            }
            if (units <= 0)
            {
                continue;
            }
            fee = PilotMarketStore.SupplyBrokerFee(world, catalog, courier.PilotId, station, price, units);
            purchases.Add(new(part.TypeId, price, units));
            free -= units * volume;
            budget -= price * units + fee;
        }
        return purchases.ToArray();
    }

    internal long[] PlaceRegionalStockBids(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot courier,
        SavedCorporation buyer,
        RegionalStockTrip trip
    )
    {
        var cart = RegionalStockBudget(world, catalog, courier, buyer, trip.Supplier, trip.Purchases);
        bool executor = CapsuleerAlliances.SovereigntyExecutorAlliance(world, buyer.Id) is not null;
        var currentStock = CurrentRegionalStockTypes(catalog, out int entosisFuel);
        List<long> ids = [];
        foreach (var purchase in cart)
        {
            if (!PilotMarketStore.HasSupplyListingSlot(world, catalog, courier.PilotId))
            {
                break;
            }
            bool currentSupply = currentStock.Contains(purchase.TypeId);
            if (!executor && currentSupply && purchase.TypeId != entosisFuel)
            {
                continue;
            }
            var asks = market.SupplyOrders(world, catalog, trip.Supplier, [purchase.TypeId], courier.PilotId, buyer.Id);
            var quote = QuoteInput(asks.Where(order => order.PriceCents <= purchase.LimitPriceCents), purchase.TypeId, purchase.Quantity);
            bool priced = ReferencePrice(catalog, purchase.TypeId) > 0;
            bool buyAvailableStock = executor && currentSupply || !priced;
            if (buyAvailableStock && quote is null)
            {
                continue;
            }
            market.BuyCorporationStock(
                world,
                catalog,
                courier.PilotId,
                trip.Supplier,
                buyer,
                [buyAvailableStock || quote?.Quantity == purchase.Quantity ? quote! : purchase],
                Replacement.OrderDays,
                ids
            );
        }
        return ids.ToArray();
    }

    internal static SavedPersonalOrder[] RegionalStockBids(
        WorldAction world,
        DockedPilot courier,
        CorporationSupplyRun run,
        RegionalStockTrip trip
    ) =>
        (trip.OrderIds ?? [])
            .Select(id => world.Set<SavedPersonalOrder>().Find(id))
            .OfType<SavedPersonalOrder>()
            .Where(bid =>
                bid.Bid && bid.PilotId == courier.PilotId && bid.StationId == trip.Supplier && bid.CorporationId == run.CorporationId
            )
            .ToArray();

    internal bool CancelRegionalStockBids(EconomyTransaction world, CatalogDbContext catalog, SavedPersonalOrder[] bids)
    {
        var outstanding = bids.Where(bid => bid.Status == PersonalOrderStatus.Open).ToArray();
        foreach (var bid in outstanding)
        {
            market.CancelCorporationBid(world, catalog, bid);
        }
        return outstanding.Length > 0;
    }

    internal static FreightManifest? CollectRegionalStock(
        EconomyTransaction world,
        CatalogDbContext catalog,
        DockedPilot courier,
        int headquarters,
        SavedPersonalOrder[] bids
    )
    {
        var hangar = Hangar(world, courier.PilotId, courier.StationId).Where(item => !item.Singleton).ToLookup(item => item.TypeId);
        var filled = bids.Select(bid => new ReplacementPart(
                bid.TypeId,
                (int)Math.Min(bid.Entered - bid.Remaining, hangar[bid.TypeId].Sum(item => (long)item.Quantity))
            ))
            .Where(part => part.Quantity > 0)
            .ToArray();
        if (
            filled.Sum(part => part.Quantity * PilotInventoryStore.Volume(catalog, part.TypeId))
            > FreeFreightVolume(world, catalog, courier)
        )
        {
            return null;
        }
        return new(
            bids.FirstOrDefault()?.Id ?? 0,
            headquarters,
            filled.Select(part => StowPurchased(world, courier, part.TypeId, part.Quantity)).ToArray()
        );
    }
}
