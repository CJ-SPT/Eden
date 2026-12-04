using System.Text.Json;
using Eden.Data.World.Alliances;
using Eden.Data.World.Corporations;
using Eden.Data.World.Inventory;
using Eden.Data.World.Planetary;
using Eden.Data.World.Propulsion;
using Eden.Gameplay.Combat;
using Eden.Gameplay.Corporations;
using Eden.Gameplay.Flight;
using Eden.Gameplay.Inventory;
using Eden.Gameplay.Market;
using Eden.Gameplay.Planetary;
using Eden.World.Catalog;
using Eden.World.Corporations;
using Eden.World.Inventory;
using Eden.World.Runtime.Economy;
using Eden.World.Skills;
using Eden.World.Sovereignty;

namespace Eden.World.Planetary;

internal sealed partial class PilotPlanetaryIndustryStore
{
    public PlanetaryGantryDeployment? LaunchGantry(long pilotId, long shipId, long itemId, long corporationId) =>
        Write<PlanetaryGantryDeployment?>(
            pilotId,
            (world, catalog, now) =>
            {
                if (world.Set<OwnedItem>().Find(itemId) is not { TypeId: PlanetaryCustomsRules.GantryType } gantry)
                {
                    return null;
                }
                var pilot = world.Pilots.Find(pilotId);
                if (
                    pilot?.ActiveShip.Position is not { } position
                    || pilot.ActiveShipId != shipId
                    || pilot.CorporationId != corporationId
                    || gantry.OwnerId != pilotId
                    || gantry.LocationId != shipId
                    || !ShipHoldRules.IsHold(gantry.FlagId)
                    || gantry.Quantity < 1
                    || world.Set<SpatialNavigationState>().Find(shipId) is { CloakModuleId: not 0 }
                )
                {
                    throw new InvalidDataException("Launch a customs gantry for your corporation from your active ship in space.");
                }
                RequireManager(world, pilotId, pilot.CorporationId, CorporationRole.StarbaseConfig);
                RequireAnchoring(world, catalog, pilotId);
                int system = position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId;
                SpacePosition point = new(position.X, position.Y, position.Z);
                var body = catalog.PlanetBodies([system]).MinBy(p => Math.Abs(point.DistanceTo(new(p.X, p.Y, p.Z)) - (p.Radius ?? 0)));
                if (body is null)
                {
                    throw new InvalidDataException("Launch the gantry near a planet.");
                }
                var planet = PlanetaryCatalogReader.Planet(catalog, body.Id);
                double altitude = point.DistanceTo(planet.Position) - planet.Radius;
                if (!planet.Colonizable || altitude > PlanetaryCustomsRules.MaximumDeploymentAltitude)
                {
                    throw new InvalidDataException("Launch the gantry near an eligible planetary orbit.");
                }
                var office = world.Set<SavedPlanetaryOffice>().Find(planet.Id);
                if (
                    office is { Stage: not PlanetaryOfficeStage.Destroyed }
                    || PlanetaryOrbitStore.SkyhookAtPlanet(world, planet.Id) is not null
                )
                {
                    throw new InvalidDataException("This planet already has a customs office, gantry or Skyhook.");
                }
                office ??= world.Add(new SavedPlanetaryOffice { PlanetId = planet.Id, SystemId = system }).Entity;
                office.CorporationId = pilot.CorporationId;
                office.OwnershipStartedAt = now;
                office.Stage = PlanetaryOfficeStage.Unanchored;
                office.StageEndsAt = 0;
                office.ReinforceHour = PlanetaryOfficeSettings.Default.ReinforceHour;
                office.PolicyJson = "";
                office.CombatJson = "";
                office.ReinforcedUntil = 0;
                if (altitude < 0)
                {
                    point = PlanetaryOrbitStore.DefaultPosition(planet);
                }
                (office.X, office.Y, office.Z) = (point.X, point.Y, point.Z);
                return new(PlanetaryRules.OfficeId(planet.Id), Consume(world, catalog, gantry, 1));
            },
            (world, catalog) =>
                world.Pilots.Find(pilotId) is { } pilot && pilot.ActiveShip.Position is { } position
                    ? position.SystemId ?? catalog.RequireStation(pilot.ActiveShip.StationId).SolarSystemId
                    : null
        );

    public IReadOnlyList<InventoryChange> ManageGantry(long pilotId, long officeId, PlanetaryGantryAction action) =>
        Write<IReadOnlyList<InventoryChange>>(
            pilotId,
            (world, catalog, now) =>
            {
                var office = RequireOffice(world, officeId);
                RequireManager(world, pilotId, office.CorporationId, CorporationRole.StarbaseConfig);
                RequireAnchoring(world, catalog, pilotId);
                PlanetaryOrbitStore.RequireNearby(world, catalog, pilotId, officeId, now);
                switch (action)
                {
                    case PlanetaryGantryAction.Anchor when office.Stage == PlanetaryOfficeStage.Unanchored:
                        office.Stage = PlanetaryOfficeStage.Gantry;
                        office.StageEndsAt = checked(now + PlanetaryCustomsRules.AnchoringDelay);
                        return [];
                    case PlanetaryGantryAction.Unanchor when office.Stage == PlanetaryOfficeStage.Gantry && office.StageEndsAt <= now:
                        if (world.Filter<OwnedItem>(item => item.LocationId == officeId).Any())
                        {
                            throw new InvalidDataException("Remove the upgrade materials before unanchoring the gantry.");
                        }
                        office.Stage = PlanetaryOfficeStage.Unanchored;
                        office.StageEndsAt = 0;
                        return [];
                    case PlanetaryGantryAction.Online when office.Stage == PlanetaryOfficeStage.Gantry && office.StageEndsAt <= now:
                        var changes = ConsumeUpgrade(world, catalog, office, officeId);
                        office.Stage = PlanetaryOfficeStage.Onlining;
                        office.StageEndsAt = checked(now + PlanetaryCustomsRules.OnliningDelay);
                        office.CombatJson = "";
                        office.ReinforcedUntil = 0;
                        return changes;
                    default:
                        throw new InvalidDataException("The gantry cannot perform that action in its current state.");
                }
            },
            (world, _) => RequireOffice(world, officeId).SystemId
        );

    public InventoryChange ScoopGantry(long pilotId, long officeId, InventoryFlag hold) =>
        Write(
            pilotId,
            (world, catalog, now) =>
            {
                var office = RequireOffice(world, officeId);
                RequireManager(world, pilotId, office.CorporationId, CorporationRole.StarbaseConfig);
                PlanetaryOrbitStore.RequireNearby(world, catalog, pilotId, officeId, now);
                if (office.Stage != PlanetaryOfficeStage.Unanchored || world.Filter<OwnedItem>(item => item.LocationId == officeId).Any())
                {
                    throw new InvalidDataException("Remove the upgrade materials before unanchoring and scooping the gantry.");
                }
                long shipId = world.Pilots.Find(pilotId)!.ActiveShipId;
                int flag = (int)hold;
                int type = PlanetaryCustomsRules.GantryType;
                var definition = catalog.RequireItem(type);
                double volume = PilotInventoryStore.Volume(catalog, type);
                var cargo = new InventoryItem(officeId, type, pilotId, shipId, flag, 1, definition.GroupId, definition.CategoryId, volume);
                if (ShipHoldRules.Definition(flag)?.Allows(cargo) != true)
                {
                    throw new InvalidDataException("This hold cannot accept a customs gantry.");
                }
                double free =
                    PilotInventoryStore.HoldCapacity(world, catalog, pilotId, shipId, flag)
                    - InventoryPersistence.UsedVolume(world, catalog, pilotId, shipId, flag);
                if (volume > free + InventoryDefinitions.ResourceTolerance)
                {
                    throw new CargoCapacityException(Math.Max(0, free), volume);
                }
                PlanetaryOrbitStore.RetireOffice(world, office, now);
                return InventoryPersistence.MergeOutput(world, catalog, pilotId, shipId, flag, type, 1);
            },
            (world, _) => RequireOffice(world, officeId).SystemId
        );

    public PlanetaryOfficeSettings ReadSettings(long pilotId, long officeId) =>
        WorldActionScope.Inspect(
            database,
            world =>
            {
                var office = RequireOffice(world, officeId);
                RequireManager(world, pilotId, office.CorporationId, CorporationRole.StationManager);
                return ReadPolicy(office);
            }
        );

    public void Configure(long pilotId, long officeId, PlanetaryOfficeSettings settings) =>
        Write(
            pilotId,
            (world, _, now) =>
            {
                settings.Validate();
                var office = RequireOffice(world, officeId);
                RequireManager(world, pilotId, office.CorporationId, CorporationRole.StationManager);
                if (!PlanetaryOrbitStore.OfficeOnline(office, now))
                {
                    throw new InvalidDataException("Choose an online customs office to configure.");
                }
                office.ReinforceHour = settings.ReinforceHour;
                office.PolicyJson = JsonSerializer.Serialize(settings);
                return true;
            },
            (world, _) => RequireOffice(world, officeId).SystemId
        );

    public void Transfer(long pilotId, long officeId, int oldOwner, int newOwner) =>
        Write(
            pilotId,
            (world, catalog, now) =>
            {
                var office = RequireOffice(world, officeId);
                RequireManager(world, pilotId, office.CorporationId, CorporationRole.Director);
                if (
                    oldOwner != office.CorporationId
                    || newOwner == oldOwner
                    || world.Set<SavedCorporation>().Find(newOwner) is not { ClosedAt: null } recipient
                    || !CorporationAdministrationStore.AcceptsStructureTransfers(recipient)
                    || !PlanetaryOrbitStore.OfficeOnline(office, now)
                    || !PlanetaryOfficeCombat.CanTransfer(world, oldOwner, newOwner, now)
                )
                {
                    throw new InvalidDataException("Choose an eligible corporation to receive the online customs office.");
                }
                PlanetaryOrbitStore.RequireNearby(world, catalog, pilotId, officeId, now);
                office.CorporationId = newOwner;
                office.OwnershipStartedAt = now;
                return true;
            },
            (world, _) => RequireOffice(world, officeId).SystemId
        );

    internal static SavedPlanetaryOffice RequireOffice(WorldAction world, long officeId) =>
        PlanetaryRules.IsOffice(officeId) && world.Set<SavedPlanetaryOffice>().Find(PlanetaryRules.OfficePlanet(officeId)) is { } office
            ? office
            : throw new InvalidDataException("Choose an existing planetary customs office.");

    internal static void RequireManager(WorldAction world, long pilotId, int corporationId, CorporationRole role)
    {
        if (
            corporationId == 0
            || world.Set<SavedCorporation>().Find(corporationId) is not { ClosedAt: null } corporation
            || !CorporationRoleStore.Has(world, pilotId, corporation, role)
        )
        {
            throw new InvalidDataException("Your corporation role does not permit managing this orbital.");
        }
    }

    private static void RequireAnchoring(WorldAction world, CatalogDbContext catalog, long pilotId)
    {
        if (PilotSkillReader.Level(world, catalog, pilotId, PlanetaryCustomsRules.AnchoringSkill) < 1)
        {
            throw new InvalidDataException("Train Anchoring to level I to deploy customs gantries.");
        }
    }

    private static PlanetaryOfficeSettings ReadPolicy(SavedPlanetaryOffice office) =>
        office.PolicyJson.Length == 0
            ? PlanetaryOfficeSettings.Default
            : JsonSerializer.Deserialize<PlanetaryOfficeSettings>(office.PolicyJson)
                ?? throw new InvalidDataException("Invalid saved customs office policy.");

    internal static InventoryChange Consume(WorldAction world, CatalogDbContext catalog, OwnedItem item, int amount)
    {
        var previous = PilotInventoryStore.Read(catalog, item);
        item.Quantity -= amount;
        if (item.Quantity == 0)
        {
            world.Remove(item);
        }
        return new(PilotInventoryStore.Read(catalog, item), previous);
    }

    private static IReadOnlyList<InventoryChange> ConsumeUpgrade(
        WorldAction world,
        CatalogDbContext catalog,
        SavedPlanetaryOffice office,
        long officeId
    )
    {
        var stock = world
            .Filter<OwnedItem>(item =>
                item.LocationId == officeId
                && item.OwnerId == office.CorporationId
                && item.FlagId == (int)InventoryFlag.SpecializedMaterialBay
            )
            .ToLookup(item => item.TypeId);
        List<InventoryChange> changes = [];
        foreach (var material in PlanetaryCustomsRules.UpgradeMaterials)
        {
            int remaining = material.Quantity;
            foreach (var stack in stock[material.TypeId].OrderBy(item => item.Id))
            {
                int used = Math.Min(remaining, stack.Quantity);
                changes.Add(Consume(world, catalog, stack, used));
                remaining -= used;
                if (remaining == 0)
                {
                    break;
                }
            }
            if (remaining != 0)
            {
                throw new InvalidDataException("The gantry does not contain all the required upgrade materials.");
            }
        }
        return changes;
    }

    private readonly record struct CustomsTariff(int Owner, double OwnerRate, double ConcordRate)
    {
        internal double Total => OwnerRate + ConcordRate;
    }

    internal long? OrbitalTransferTax(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        long officeId,
        IReadOnlyList<PlanetaryCommodity> commodities,
        long now,
        bool import = false
    )
    {
        var tariff = Tariff(world, catalog, pilotId, officeId, now);
        if (tariff is not { } rate)
        {
            return null;
        }
        var definitions = PlanetaryCatalogReader.Read(catalog);
        return checked(
            PlanetaryRules.TaxCents(definitions, commodities, rate.OwnerRate, import)
            + PlanetaryRules.TaxCents(definitions, commodities, rate.ConcordRate, import)
        );
    }

    private CustomsTariff? Tariff(WorldAction world, CatalogDbContext catalog, long pilotId, long officeId, long now)
    {
        if (PlanetaryOrbitStore.Skyhook(world, officeId) is { } skyhook)
        {
            return PlanetaryOrbitStore.SkyhookOnline(skyhook.Hook, now)
                ? CorporationTariff(
                    world,
                    catalog,
                    pilotId,
                    skyhook.Structure.CorporationId,
                    skyhook.Structure.SystemId,
                    SovereigntyResourceStore.ReadSkyhookOrbitalSettings(skyhook.Hook, skyhook.Structure)
                )
                : null;
        }
        var office = RequireOffice(world, officeId);
        if (!PlanetaryOrbitStore.OfficeOnline(office, now))
        {
            return null;
        }
        if (office.CorporationId == 0)
        {
            return new(PlanetaryOrbitStore.InterbusCorporation, PlanetaryRules.CustomsTaxRate(database.Settings.PlanetaryIndustry), 0);
        }
        return CorporationTariff(world, catalog, pilotId, office.CorporationId, office.SystemId, ReadPolicy(office));
    }

    private static CustomsTariff? CorporationTariff(
        WorldAction world,
        CatalogDbContext catalog,
        long pilotId,
        int ownerCorporationId,
        int systemId,
        PlanetaryOfficeSettings settings
    )
    {
        if (world.Set<SavedCorporation>().Find(ownerCorporationId) is not { ClosedAt: null })
        {
            return null;
        }
        var pilot = world.Pilots.Find(pilotId) ?? throw new InvalidDataException("Choose an active pilot.");
        int? ownerAlliance = world.Set<SavedAllianceMember>().Find(ownerCorporationId)?.AllianceId;
        int? pilotAlliance = world.Set<SavedAllianceMember>().Find(pilot.CorporationId)?.AllianceId;
        double standing =
            (pilotAlliance is int alliance ? world.Set<SavedCorporationContact>().Find(ownerCorporationId, (long)alliance)?.Standing : null)
            ?? world.Set<SavedCorporationContact>().Find(ownerCorporationId, (long)pilot.CorporationId)?.Standing
            ?? 0;
        double? rate =
            pilot.CorporationId == ownerCorporationId ? settings.TaxRates.Corporation
            : settings.AllowAlliance && ownerAlliance is not null && ownerAlliance == pilotAlliance ? settings.TaxRates.Alliance
            : settings.AllowStandings && standing >= settings.MinimumStanding ? settings.TaxRates.AtStanding(standing)
            : null;
        if (rate is not double ownerRate)
        {
            return null;
        }
        double concordRate =
            catalog.Definitions.SystemSecurity.GetValueOrDefault(systemId) >= CrimewatchRules.HighSecurity
                ? (10 - Math.Clamp(PilotSkillReader.Level(world, catalog, pilotId, PlanetaryRules.CustomsExpertiseSkill), 0, 5)) / 100d
                : 0;
        return new(ownerCorporationId, ownerRate, concordRate);
    }

    private static long PayTariff(
        WorldAction world,
        PlanetaryCatalog catalog,
        long pilotId,
        int planetId,
        int? sponsor,
        CustomsTariff tariff,
        IReadOnlyList<PlanetaryCommodity> commodities,
        bool import,
        long now
    )
    {
        var kind = import ? WalletEntryType.PlanetaryImportTax : WalletEntryType.PlanetaryExportTax;
        long ownerTax = PlanetaryRules.TaxCents(catalog, commodities, tariff.OwnerRate, import);
        long concordTax = PlanetaryRules.TaxCents(catalog, commodities, tariff.ConcordRate, import);
        long balance = Pay(world, sponsor, pilotId, tariff.Owner, planetId, kind, ownerTax, now);
        if (ownerTax > 0 && tariff.Owner != PlanetaryOrbitStore.InterbusCorporation)
        {
            CorporationWalletStore.Pay(world, tariff.Owner, sponsor is int owner ? owner : pilotId, planetId, kind, ownerTax, now);
        }
        return concordTax == 0
            ? balance
            : Pay(world, sponsor, pilotId, PlanetaryCustomsRules.ConcordCorporation, planetId, kind, concordTax, now);
    }
}
