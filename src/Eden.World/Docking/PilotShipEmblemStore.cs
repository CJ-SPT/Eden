using System.Collections.Frozen;
using Eden.Data.World.Alliances;
using Eden.Data.World.Docking;
using Eden.Data.World.Inventory;
using Eden.Data.World.Market;
using Eden.Gameplay.Docking;
using Eden.Gameplay.Market;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Runtime;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;

namespace Eden.World.Docking;

[Injectable]
internal sealed class PilotShipEmblemStore(WorldDatabase database) : IPilotShipEmblems
{
    // The pinned fitting UI selects indices 0 and 1. Its indexcast reserves six bits for them.
    private const int SlotIndexBits = 6;
    private const int CorporationSlot = 0;
    private const int AllianceSlot = 1;

    private sealed record SlotDefinition(int LicenseTypeId, int HullTypeId, int Index, ShipEmblemKind Kind);

    private static readonly CatalogDefinition<FrozenDictionary<int, SlotDefinition[]>> SlotsByHull = new(
        "ship-emblem-slots-by-hull",
        (catalog, _) =>
            catalog
                .Definitions.Pin(CatalogData.Client.Shipcosmeticlicenses)
                .Values.Where(row =>
                    row.ShipTypeID is > 0 and <= int.MaxValue
                    && row.ShipCosmeticLicenseTypeID is > 0 and <= int.MaxValue
                    && row.SlotGroup is >= 0 and <= (int.MaxValue >> SlotIndexBits)
                    && row.CosmeticType is (long)ShipEmblemKind.Corporation or (long)ShipEmblemKind.Alliance
                )
                .Select(row => new SlotDefinition(
                    (int)row.ShipCosmeticLicenseTypeID!.Value,
                    (int)row.ShipTypeID!.Value,
                    ((int)row.SlotGroup!.Value << SlotIndexBits)
                        | (row.CosmeticType == (long)ShipEmblemKind.Corporation ? CorporationSlot : AllianceSlot),
                    (ShipEmblemKind)row.CosmeticType!.Value
                ))
                .GroupBy(slot => slot.HullTypeId)
                .ToFrozenDictionary(group => group.Key, group => group.ToArray())
    );

    public ShipEmblemFitting? Read(long accountId, long? pilotId, long shipId) =>
        Resident.Economy.Inspect(
            world =>
            {
                if (
                    accountId <= 0
                    || world.Ships.Find(shipId) is not { } ship
                    || world.Pilots.Find(ship.OwnerId) is not { } owner
                    || owner.AccountId != accountId
                    || (pilotId is not null ? pilotId != owner.Id : owner.ActiveShipId != shipId)
                    || PilotShipSkinStore.AccessibleShip(world, owner.Id, shipId) is null
                )
                {
                    return null;
                }
                return ReadFitting(world, ship, HasAlliance(world, owner.CorporationId));
            },
            pilotId is long selected ? new(pilots: [selected], ships: [shipId]) : new(ships: [shipId])
        );

    public ShipEmblemAppearance ReadAppearance(long pilotId, long shipId) =>
        LiveWorld
            .Find(database.Path)
            ?.Economy.Inspect(
                world =>
                    world.Ships.Find(shipId) is { OwnerId: var owner } ship && owner == pilotId && world.Pilots.Find(owner) is { } pilot
                        ? ReadFitting(world, ship, HasAlliance(world, pilot.CorporationId)).Appearance
                        : ShipEmblemAppearance.None,
                new(pilots: [pilotId], ships: [shipId])
            )
        ?? ShipEmblemAppearance.None;

    public void Apply(long accountId, long pilotId, long shipId, int backendSlot, ShipEmblemKind? kind)
    {
        using var world = Resident.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        if (accountId <= 0 || world.Pilots.Find(pilotId) is not { } pilot || pilot.AccountId != accountId)
        {
            throw new UnauthorizedAccessException("The character does not belong to this account.");
        }
        var ship =
            PilotShipSkinStore.AccessibleShip(world, pilotId, shipId)
            ?? throw new UnauthorizedAccessException("Use an accessible ship owned by this character.");

        using CatalogDbContext catalog = new(database.CatalogPath);
        var slots = catalog.Definitions.GlobalDefinition(SlotsByHull).GetValueOrDefault(ship.TypeId) ?? [];
        var slot = slots.FirstOrDefault(slot => slot.Index == backendSlot && (kind is null || slot.Kind == kind));
        if (slot is null)
        {
            throw new InvalidDataException("This ship type does not have that emblem slot.");
        }
        bool hasAlliance = HasAlliance(world, pilot.CorporationId);
        if (
            kind is not null
            && (
                !slots.Any(candidate =>
                    candidate.Index == backendSlot
                    && candidate.Kind == kind
                    && world.Set<SavedShipEmblemLicense>().Find(pilotId, candidate.LicenseTypeId) is { } license
                    && license.HullTypeId == ship.TypeId
                    && license.Kind == kind
                ) || (kind == ShipEmblemKind.Alliance && !hasAlliance)
            )
        )
        {
            throw new UnauthorizedAccessException("This character is not eligible to display that emblem.");
        }

        var saved = world.Set<SavedShipEmblemFit>().Find(shipId, backendSlot);
        if (kind is null)
        {
            if (saved is not null)
            {
                world.Remove(saved);
            }
        }
        else if (saved?.PilotId != pilotId || saved.Kind != kind)
        {
            var fit = saved ?? world.Add(new SavedShipEmblemFit { ShipId = shipId, BackendSlot = backendSlot }).Entity;
            fit.PilotId = pilotId;
            fit.Kind = kind.Value;
        }
        world.Commit();
    }

    private static bool HasAlliance(WorldAction world, int corporationId) =>
        world.Set<SavedAllianceMember>().Find(corporationId)?.AllianceId is > 0;

    private static ShipEmblemFitting ReadFitting(WorldAction world, Ship ship, bool hasAlliance) =>
        new(
            ship.Id,
            [
                .. world
                    .Filter<SavedShipEmblemFit>(fit => fit.ShipId == ship.Id)
                    .Where(fit => fit.PilotId == ship.OwnerId && (fit.Kind == ShipEmblemKind.Corporation || hasAlliance))
                    .OrderBy(fit => fit.BackendSlot)
                    .Select(fit => new ShipEmblemSlot(fit.BackendSlot, fit.Kind)),
            ]
        );

    private LiveWorld Resident =>
        LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Ship emblems require the resident world.");
}
