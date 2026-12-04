using Eden.Data.World.Combat;
using Eden.Gameplay.Dogma;
using Eden.Gameplay.Flight;
using Eden.Infrastructure.Registration;
using Eden.World.Catalog;
using Eden.World.Fittings;
using Eden.World.Runtime;
using Eden.World.Storage;

namespace Eden.World.Flight;

[Injectable]
internal sealed class PilotWarpDriveStore(WorldDatabase database) : IPilotWarpDrive
{
    public WarpCapacitorPayment Activate(long pilotId, long shipId, double distance, long now)
    {
        var live = LiveWorld.Find(database.Path) ?? throw new InvalidOperationException("Warp requires the resident world.");
        using var transaction = live.Economy.Begin(new(pilots: [pilotId], ships: [shipId]));
        using CatalogDbContext catalog = new(database.CatalogPath);
        Eden.World.Sovereignty.EntosisPersistence.RequireTravel(transaction, shipId, now);
        PilotCapitalTravelStore.RequireMobile(transaction, catalog, pilotId, shipId, now);
        PilotCapitalTravelStore.RequireReclonerInactive(transaction, shipId, now);
        Eden.World.Combat.LanceDisruption.RequireTravel(transaction, shipId, now);
        if (Eden.World.Propulsion.PilotSpatialModuleStore.FieldScrambled(transaction, shipId, now))
        {
            throw new InvalidDataException("The capital micro jump field prevents your ship from warping.");
        }
        if (transaction.Set<SavedLanceDisruption>().Find(shipId)?.OscillatorEndsAt > now)
        {
            throw new InvalidDataException("The transportation field prevents your ship from warping.");
        }
        if (Eden.World.Repair.PilotSupportModuleStore.HighSlotActive(transaction, shipId, now))
        {
            throw new InvalidDataException("The active support module prevents your ship from warping.");
        }
        var pilot = transaction.Pilots.SingleOrDefault(p => p.Id == pilotId && p.ActiveShipId == shipId);
        if (pilot?.ActiveShip.Position is null)
        {
            throw new InvalidDataException("An active ship in space is required to warp.");
        }
        var attributes = PilotFittingStore.ShipAttributes(transaction, catalog, pilot);
        double automaticStrength = Eden.World.Sovereignty.SkyhookAutomaticTackle.WarpStrength(transaction, shipId, now);
        if (automaticStrength > 0 && attributes.GetValueOrDefault(DogmaAttributeId.WarpScrambleStatus) + automaticStrength > 0)
        {
            throw new InvalidDataException("Skyhook warp disruption is stronger than your ship's warp core strength.");
        }
        if (!attributes.TryGetValue(DogmaAttributeId.WarpCapacitorNeed, out double need))
        {
            throw new InvalidDataException("This ship has no warp capacitor profile.");
        }
        var payment = WarpCapacitorRules.Pay(
            distance,
            attributes.GetValueOrDefault(DogmaAttributeId.Mass),
            need,
            ShipResources.Capacitor(transaction, shipId, attributes, now)
        );
        ShipResources.SpendCapacitor(transaction, shipId, attributes, payment.Cost, now);
        transaction.Commit();
        return payment;
    }
}
