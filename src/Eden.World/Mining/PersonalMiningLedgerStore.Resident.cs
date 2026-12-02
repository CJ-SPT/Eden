using Eden.Data.World.Characters;
using Eden.Data.World.Mining;
using Eden.Data.World.Structures;
using Eden.Gameplay.Mining;
using Eden.Gameplay.Structures;
using Eden.Infrastructure.Registration;
using Eden.World.Runtime.Economy;
using Eden.World.Storage;
using Microsoft.EntityFrameworkCore;

namespace Eden.World.Mining;

internal sealed partial class PersonalMiningLedgerStore
{
    internal static void Record(WorldAction world, Pilot pilot, WorldAsteroid resource, long now, MiningLedgerQuantity mined)
    {
        var quantity = MiningLedgerRules.Add(new(0, 0, 0), mined);
        if (quantity.Collected == 0 && quantity.Wasted == 0)
        {
            return;
        }
        long day = MiningLedgerRules.Day(now);
        int product = PhasedMiningRules.HarvestedType(resource.TypeId);
        var logs = world.Set<SavedPersonalMiningLog>();
        SavedPersonalMiningLog? saved;
        if (logs is EconomySet<SavedPersonalMiningLog, EconomySavedPersonalMiningLog> resident)
        {
            var daily = resident
                .IndexedSnapshots(nameof(SavedPersonalMiningLog.PilotId), pilot.Id)
                .SingleOrDefault(l =>
                    l.PilotId == pilot.Id
                    && l.Day == day
                    && l.CorporationId == pilot.CorporationId
                    && l.SystemId == resource.SystemId
                    && l.TypeId == product
                );
            saved = daily is null ? null : resident.Find(daily.Id);
        }
        else
        {
            saved = logs.SingleOrDefault(l =>
                l.PilotId == pilot.Id
                && l.Day == day
                && l.CorporationId == pilot.CorporationId
                && l.SystemId == resource.SystemId
                && l.TypeId == product
            );
        }
        if (saved is null)
        {
            // Retire only this pilot's old daily buckets, when a new bucket is first written.
            // Repeated cycles update one row instead of retaining a per-cycle history.
            long first = MiningLedgerRules.EarliestDay(now);
            world.RemoveRange(world.Set<SavedPersonalMiningLog>().Where(l => l.PilotId == pilot.Id && l.Day < first));
            saved = world
                .Add(
                    new SavedPersonalMiningLog
                    {
                        PilotId = pilot.Id,
                        Day = day,
                        CorporationId = pilot.CorporationId,
                        SystemId = resource.SystemId,
                        TypeId = product,
                    }
                )
                .Entity;
        }
        var total = MiningLedgerRules.Add(new(saved.Quantity, saved.Critical, saved.Wasted), quantity);
        saved.Quantity = total.Collected;
        saved.Critical = total.Critical;
        saved.Wasted = total.Wasted;
        if (
            !MoonMiningRules.IsMoonRock(resource.Id)
            || world.Set<SavedMoonExtraction>().Find(MoonMiningRules.ExtractionId(resource.Id)) is not { } extraction
        )
        {
            return;
        }
        long structureId = extraction.StructureId;
        var moon = world
            .Filter<SavedMoonMiningLog>(l =>
                l.StructureId == structureId
                && l.Day == day
                && l.PilotId == pilot.Id
                && l.CorporationId == pilot.CorporationId
                && l.TypeId == resource.TypeId
            )
            .SingleOrDefault();
        if (moon is null)
        {
            long first = MiningLedgerRules.EarliestDay(now);
            world.RemoveRange(world.Filter<SavedMoonMiningLog>(l => l.StructureId == structureId && l.Day < first));
            moon = world
                .Add(
                    new SavedMoonMiningLog
                    {
                        StructureId = structureId,
                        PilotId = pilot.Id,
                        Day = day,
                        CorporationId = pilot.CorporationId,
                        SystemId = resource.SystemId,
                        TypeId = resource.TypeId,
                    }
                )
                .Entity;
        }
        var moonTotal = MiningLedgerRules.Add(new(moon.Quantity, moon.Critical, moon.Wasted), quantity);
        moon.Quantity = moonTotal.Collected;
        moon.Critical = moonTotal.Critical;
        moon.Wasted = moonTotal.Wasted;
    }
}
